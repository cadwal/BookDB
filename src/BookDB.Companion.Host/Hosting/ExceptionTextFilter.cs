using System;
using Microsoft.Extensions.Logging;

namespace BookDB.Companion.Host.Hosting;

/// <summary>
/// Passes log lines on to the desktop's diagnostic log, and from any category but the companion's own, an
/// exception's type in place of its text. The web and gRPC servers log whatever a call threw, and that text can
/// hold what the phone sent; the companion's own lines are written with that in mind, the servers' are not.
/// </summary>
internal sealed class ExceptionTextFilter(ILoggerProvider inner, string ownCategory) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName)
    {
        var logger = inner.CreateLogger(categoryName);
        return categoryName.StartsWith(ownCategory, StringComparison.Ordinal) ? logger : new TypeOnlyLogger(logger);
    }

    /// <summary>The inner provider outlives the host: the desktop hands the same one to the next.</summary>
    public void Dispose()
    {
    }

    private sealed class TypeOnlyLogger(ILogger inner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => inner.BeginScope(state);

        public bool IsEnabled(LogLevel logLevel) => inner.IsEnabled(logLevel);

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            string message = formatter(state, null);
            if (exception is not null)
            {
                message = $"{message} ({exception.GetType().Name})";
            }

            inner.Log(logLevel, eventId, message, null, static (text, _) => text);
        }
    }
}
