using System;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace BookDB.Desktop.Companion;

/// <summary>
/// The companion's diagnostic log: files of its own beside the app's log, with a level switch of their own.
/// The app's level cannot carry it, since the companion logs at Debug and the app usually runs at Warning,
/// and turning the app's level down would bring every other component's chatter with it. Nor can the app's
/// file: anything on the network can make the companion log a line, so its log has a limit, at which the oldest
/// lines go.
/// </summary>
public sealed class CompanionDiagnostics : IDisposable
{
    /// <summary>Serilog has no Off level; a minimum above Fatal writes nothing.</summary>
    private const LogEventLevel Off = LogEventLevel.Fatal + 1;

    private const string OutputTemplate = "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}";

    /// <summary>Two files of 1 MB, as the phone keeps.</summary>
    private const long FileSizeLimitBytes = 1024 * 1024;

    private const int RetainedFileCount = 2;

    private readonly LoggingLevelSwitch _level;
    private readonly Logger _logger;

    public CompanionDiagnostics(string logPath, bool enabled)
    {
        _level = new LoggingLevelSwitch(enabled ? LogEventLevel.Debug : Off);
        _logger = new LoggerConfiguration()
            .MinimumLevel.ControlledBy(_level)
            .WriteTo.File(
                logPath,
                outputTemplate: OutputTemplate,
                fileSizeLimitBytes: FileSizeLimitBytes,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: RetainedFileCount)
            .CreateLogger();
        Provider = new SerilogLoggerProvider(_logger);
    }

    /// <summary>What the companion host logs through. It asks the switch on every line, so a change applies
    /// to a host already running.</summary>
    public ILoggerProvider Provider { get; }

    public bool Enabled
    {
        get => _level.MinimumLevel != Off;
        set => _level.MinimumLevel = value ? LogEventLevel.Debug : Off;
    }

    public void Dispose() => _logger.Dispose();
}
