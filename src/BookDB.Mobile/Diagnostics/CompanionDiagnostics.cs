using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace BookDB.Mobile.Diagnostics;

/// <summary>
/// The phone's log of how it finds and reaches the computer: a rolling file in the app's private folder,
/// written only while the switch is on, and taken off the phone only when the user shares it.
/// </summary>
/// <remarks>
/// <see cref="Logger"/> is handed out once, at composition, and asks the switch on every line, so turning it
/// on reaches every component already holding it. The file itself is opened only while the switch is on:
/// off, nothing is created on disk, not even an empty file.
/// </remarks>
public sealed class CompanionDiagnostics : IDisposable
{
    /// <summary>Serilog has no Off level; a minimum above Fatal writes nothing.</summary>
    private const LogEventLevel Off = LogEventLevel.Fatal + 1;

    private const string OutputTemplate = "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}";

    /// <summary>Two files of 1 MB: enough for a session of retries, small enough to attach to a mail.</summary>
    private const long FileSizeLimitBytes = 1024 * 1024;

    private const int RetainedFileCount = 2;

    private readonly LoggingLevelSwitch _level;
    private readonly string _logDirectory;
    private readonly string _switchPath;
    private readonly string _appVersion;
    private readonly object _gate = new();
    private readonly Logger _front;

    private Logger? _file;

    public CompanionDiagnostics(string appDataDirectory, string appVersion)
    {
        _logDirectory = Path.Combine(appDataDirectory, "logs");
        _switchPath = Path.Combine(appDataDirectory, "diagnostics.on");
        _appVersion = appVersion;
        _level = new LoggingLevelSwitch(Off);
        _front = new LoggerConfiguration()
            .MinimumLevel.ControlledBy(_level)
            .WriteTo.Sink(new ToCurrentFile(this))
            .CreateLogger();

        if (File.Exists(_switchPath))
            Open();
    }

    /// <summary>What the connection, discovery and pairing code log through.</summary>
    public ILogger Logger => _front;

    /// <summary>Saved across restarts, so a fault that needs a restart to show is still caught. A change that cannot
    /// be saved is not made: the switch reads as it did, which is how a caller can tell.</summary>
    public bool Enabled
    {
        get => _level.MinimumLevel != Off;
        set
        {
            if (value == Enabled)
                return;

            if (!TrySave(value))
                return;

            if (value)
            {
                Open();
            }
            else
            {
                _front.Information("Diagnostics off");
                Close();
            }
        }
    }

    /// <summary>The log's files, oldest first; empty until the switch has been on.</summary>
    public IReadOnlyList<string> LogFiles => Directory.Exists(_logDirectory)
        ? [.. Directory.GetFiles(_logDirectory, "companion*.log").Order(StringComparer.Ordinal)]
        : [];

    public void Dispose()
    {
        Close();
        _front.Dispose();
    }

    private bool TrySave(bool enabled)
    {
        try
        {
            if (enabled)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_switchPath)!);
                File.WriteAllBytes(_switchPath, []);
            }
            else
            {
                File.Delete(_switchPath);
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _front.Warning("Diagnostics switch not saved: {Failure}", exception.GetType().Name);
            return false;
        }
    }

    private void Open()
    {
        lock (_gate)
        {
            // With no interval the first file is companion.log and the next companion_001.log, which sort
            // oldest first.
            _file = new LoggerConfiguration()
                .MinimumLevel.Verbose()
                .WriteTo.File(
                    Path.Combine(_logDirectory, "companion.log"),
                    outputTemplate: OutputTemplate,
                    fileSizeLimitBytes: FileSizeLimitBytes,
                    rollOnFileSizeLimit: true,
                    retainedFileCountLimit: RetainedFileCount)
                .CreateLogger();
        }

        _level.MinimumLevel = LogEventLevel.Debug;
        _front.Information(
            "Diagnostics on: BookDB {AppVersion} on {OperatingSystem}", _appVersion, RuntimeInformation.OSDescription);
    }

    private void Close()
    {
        _level.MinimumLevel = Off;
        lock (_gate)
        {
            try
            {
                _file?.Dispose();
            }
            catch (IOException)
            {
                // Closing writes out what is left, which a full disk refuses. Those lines are lost either way.
            }

            _file = null;
        }
    }

    private void Write(LogEvent logEvent)
    {
        lock (_gate)
        {
            _file?.Write(logEvent);
        }
    }

    /// <summary>Not disposable, unlike the owner: the front logger disposes its sinks, and the owner is what
    /// disposes the front logger.</summary>
    private sealed class ToCurrentFile(CompanionDiagnostics owner) : ILogEventSink
    {
        public void Emit(LogEvent logEvent) => owner.Write(logEvent);
    }
}
