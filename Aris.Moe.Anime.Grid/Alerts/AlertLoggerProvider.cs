using System.Diagnostics;
using Aris.Moe.Anime.Grid.Core.Alerts;
using Aris.Moe.Anime.Grid.Services;

namespace Aris.Moe.Anime.Grid.Alerts;

/// <summary>
/// Turns every error the app logs (unhandled request exceptions, crashed background services, our own LogError) into an
/// <see cref="AlertKind.Error"/> alert. The alert carries the log category, the message template (never its values,
/// which can hold player IDs or addresses) and the exception's type and where it came from, not its message.
/// </summary>
public sealed class AlertLoggerProvider(IServiceProvider services) : ILoggerProvider
{
    private IAlerts? _alerts;

    // Resolved on first use: the logger factory is built before the services this needs.
    private IAlerts Alerts => _alerts ??= services.GetRequiredService<IAlerts>();

    public ILogger CreateLogger(string categoryName) => new AlertLogger(this, categoryName);

    public void Dispose()
    {
    }

    public static string? Describe(string category, LogLevel level, object? state, Exception? exception)
    {
        if (level < LogLevel.Error)
            return null;
        // The alert machinery's own trouble must not alert again.
        if (category.StartsWith(typeof(AlertLoggerProvider).Namespace!, StringComparison.Ordinal))
            return null;
        if (exception is OperationCanceledException or NewPlayerRefusedException)
            return null;

        var template = state is IReadOnlyList<KeyValuePair<string, object?>> values
            ? values.FirstOrDefault(v => v.Key == "{OriginalFormat}").Value as string
            : null;

        var text = $"{level} in `{category}`";
        if (!string.IsNullOrWhiteSpace(template))
            text += $": {template}";
        if (exception != null)
        {
            var inner = exception is AggregateException { InnerException: { } first } ? first : exception;
            text += $"\nException: `{inner.GetType().FullName}`";
            if (OurFrame(inner) is { } where)
                text += $" at `{where}`";
        }

        return text;
    }

    /// <summary>
    /// The innermost method of this app in the stack trace, as Type.Method.
    /// </summary>
    private static string? OurFrame(Exception exception)
    {
        foreach (var e in Chain(exception))
        {
            var method = new StackTrace(e, false).GetFrames()
                .Select(f => f.GetMethod())
                .FirstOrDefault(m => m?.DeclaringType?.FullName?.StartsWith("Aris.Moe", StringComparison.Ordinal) == true);
            if (method != null)
                return $"{method.DeclaringType!.FullName}.{method.Name}";
        }

        return null;

        static IEnumerable<Exception> Chain(Exception e)
        {
            for (var current = e; current != null; current = current.InnerException)
                yield return current;
        }
    }

    private sealed class AlertLogger(AlertLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error && logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;
            try
            {
                if (Describe(category, logLevel, state, exception) is { } text)
                    provider.Alerts.Raise(AlertKind.Error, text);
            }
            catch
            {
                // Logging must never throw.
            }
        }
    }
}
