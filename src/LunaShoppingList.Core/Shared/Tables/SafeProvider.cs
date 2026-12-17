// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Tables;

/// <summary>Runs a plugin's per-frame value provider so one that throws can never break a table: it is ignored from then on.</summary>
/// <typeparam name="T">The value the provider returns.</typeparam>
public sealed class SafeProvider<T>
{
    private readonly Func<T>? provider;

    /// <summary>Wraps a provider; null means there is none.</summary>
    public SafeProvider(Func<T>? provider)
    {
        this.provider = provider;
    }

    /// <summary>True once the provider has thrown; it is not called again after that.</summary>
    public bool Failed { get; private set; }

    /// <summary>Calls the provider. False when there is none, it already failed, or it threw this time.</summary>
    public bool TryGet(out T value)
    {
        value = default!;
        if (provider is null || Failed)
        {
            return false;
        }

        try
        {
            value = provider();
            return true;
        }
        catch (Exception)
        {
            Failed = true;
            value = default!;
            return false;
        }
    }
}
