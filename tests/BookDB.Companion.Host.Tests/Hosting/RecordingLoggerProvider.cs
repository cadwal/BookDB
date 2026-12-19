using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;

namespace BookDB.Companion.Host.Tests.Hosting;

/// <summary>Stands in for the desktop's diagnostic log: records everything the host offers it, at every level,
/// with the exception's text as the file would carry it.</summary>
internal sealed class RecordingLoggerProvider : ILoggerProvider
{
    internal sealed record Entry(string Category, LogLevel Level, string Message, string? Exception);

    private readonly List<Entry> _entries = [];

    public IReadOnlyList<Entry> Entries
    {
        get
        {
            lock (_entries)
                return [.. _entries];
        }
    }

    public ILogger CreateLogger(string categoryName) => new Recorder(this, categoryName);

    public void Dispose() { }

    private sealed class Recorder(RecordingLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            lock (owner._entries)
                owner._entries.Add(new Entry(category, logLevel, formatter(state, exception), exception?.ToString()));
        }
    }
}
