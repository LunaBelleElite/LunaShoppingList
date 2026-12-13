using Dalamud.Plugin.Services;
using LunaShoppingList.Core;
using Serilog;
using Serilog.Events;

namespace LunaShoppingList.Adapters;

/// <summary>
/// The one log every part of the plugin is given. Each call is first written to the plugin's own log file (every level,
/// Debug and Verbose included, whatever level Dalamud's log is set to keep), then passed on to Dalamud's log unchanged.
/// Writing the file never throws and never logs through this wrapper, so a broken file cannot recurse. Only calls through
/// <see cref="Logger"/> (the raw Serilog logger) bypass the file; nothing in the plugin uses it. The file itself is tested in Core; this forwarding is compile-checked only.
/// </summary>
internal sealed class CapturingPluginLog : IPluginLog
{
    private readonly IPluginLog _inner;
    private readonly PluginLogFile? _file;
    private readonly Func<DateTimeOffset> _clock;

    /// <summary>Wraps Dalamud's log.</summary>
    /// <param name="inner">Dalamud's log for this plugin.</param>
    /// <param name="file">The plugin's own log file, or null when it could not be set up (then this only passes calls on).</param>
    /// <param name="clock">Time for each line.</param>
    public CapturingPluginLog(IPluginLog inner, PluginLogFile? file, Func<DateTimeOffset> clock)
    {
        _inner = inner;
        _file = file;
        _clock = clock;
    }

    /// <inheritdoc/>
    public ILogger Logger => _inner.Logger;

    /// <inheritdoc/>
    public LogEventLevel MinimumLogLevel
    {
        get => _inner.MinimumLogLevel;
        set => _inner.MinimumLogLevel = value;
    }

    /// <inheritdoc/>
    public void Fatal(string messageTemplate, params object[] values) { Capture(PluginLogLevel.Fatal, null, messageTemplate, values); _inner.Fatal(messageTemplate, values); }

    /// <inheritdoc/>
    public void Fatal(Exception? exception, string messageTemplate, params object[] values) { Capture(PluginLogLevel.Fatal, exception, messageTemplate, values); _inner.Fatal(exception, messageTemplate, values); }

    /// <inheritdoc/>
    public void Error(string messageTemplate, params object[] values) { Capture(PluginLogLevel.Error, null, messageTemplate, values); _inner.Error(messageTemplate, values); }

    /// <inheritdoc/>
    public void Error(Exception? exception, string messageTemplate, params object[] values) { Capture(PluginLogLevel.Error, exception, messageTemplate, values); _inner.Error(exception, messageTemplate, values); }

    /// <inheritdoc/>
    public void Warning(string messageTemplate, params object[] values) { Capture(PluginLogLevel.Warning, null, messageTemplate, values); _inner.Warning(messageTemplate, values); }

    /// <inheritdoc/>
    public void Warning(Exception? exception, string messageTemplate, params object[] values) { Capture(PluginLogLevel.Warning, exception, messageTemplate, values); _inner.Warning(exception, messageTemplate, values); }

    /// <inheritdoc/>
    public void Information(string messageTemplate, params object[] values) { Capture(PluginLogLevel.Information, null, messageTemplate, values); _inner.Information(messageTemplate, values); }

    /// <inheritdoc/>
    public void Information(Exception? exception, string messageTemplate, params object[] values) { Capture(PluginLogLevel.Information, exception, messageTemplate, values); _inner.Information(exception, messageTemplate, values); }

    /// <inheritdoc/>
    public void Info(string messageTemplate, params object[] values) { Capture(PluginLogLevel.Information, null, messageTemplate, values); _inner.Info(messageTemplate, values); }

    /// <inheritdoc/>
    public void Info(Exception? exception, string messageTemplate, params object[] values) { Capture(PluginLogLevel.Information, exception, messageTemplate, values); _inner.Info(exception, messageTemplate, values); }

    /// <inheritdoc/>
    public void Debug(string messageTemplate, params object[] values) { Capture(PluginLogLevel.Debug, null, messageTemplate, values); _inner.Debug(messageTemplate, values); }

    /// <inheritdoc/>
    public void Debug(Exception? exception, string messageTemplate, params object[] values) { Capture(PluginLogLevel.Debug, exception, messageTemplate, values); _inner.Debug(exception, messageTemplate, values); }

    /// <inheritdoc/>
    public void Verbose(string messageTemplate, params object[] values) { Capture(PluginLogLevel.Verbose, null, messageTemplate, values); _inner.Verbose(messageTemplate, values); }

    /// <inheritdoc/>
    public void Verbose(Exception? exception, string messageTemplate, params object[] values) { Capture(PluginLogLevel.Verbose, exception, messageTemplate, values); _inner.Verbose(exception, messageTemplate, values); }

    /// <inheritdoc/>
    public void Write(LogEventLevel level, Exception? exception, string messageTemplate, params object[] values)
    {
        Capture(Map(level), exception, messageTemplate, values);
        _inner.Write(level, exception, messageTemplate, values);
    }

    private static PluginLogLevel Map(LogEventLevel level) => level switch
    {
        LogEventLevel.Verbose => PluginLogLevel.Verbose,
        LogEventLevel.Debug => PluginLogLevel.Debug,
        LogEventLevel.Information => PluginLogLevel.Information,
        LogEventLevel.Warning => PluginLogLevel.Warning,
        LogEventLevel.Error => PluginLogLevel.Error,
        _ => PluginLogLevel.Fatal,
    };

    // Record never throws; the clock is the only other thing run here.
    private void Capture(PluginLogLevel level, Exception? exception, string? template, object[]? values) =>
        _file?.Record(_clock(), level, template, values, exception);
}
