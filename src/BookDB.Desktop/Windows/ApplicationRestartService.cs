using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using BookDB.Desktop.Startup;
using BookDB.Desktop.Localization;
using BookDB.Logic.Cataloguing;
using Serilog;

namespace BookDB.Desktop.Windows;

/// <inheritdoc />
public sealed class ApplicationRestartService : IApplicationRestartService
{
    /// <summary>
    /// How long a restart waits for the shutdown before it restarts anyway (*judged*: above settings 5 s, backup 10 s
    /// and three 3 s steps, so only a hung step reaches it, or a large library's archive still being written. That
    /// backup is lost with the process, leaves no file that looks whole, and is due again at the next close).
    /// </summary>
    internal static readonly TimeSpan DefaultShutdownTimeout = TimeSpan.FromSeconds(30);

    private readonly IWindowService _windowService;
    private readonly AppDataLocation _location;
    private readonly IApplicationShutdown _shutdown;
    private readonly IBatchQueueProcessor _batchProcessor;
    private readonly TimeSpan _shutdownTimeout;
    private readonly Action<ProcessStartInfo> _startProcess;
    private readonly Action _exit;
    private readonly ILogger _logger;

    public ApplicationRestartService(
        IWindowService windowService, AppDataLocation location, IApplicationShutdown shutdown, IBatchQueueProcessor batchProcessor)
        : this(windowService, location, shutdown, batchProcessor, DefaultShutdownTimeout, info => Process.Start(info), ExitLifetime, Log.Logger)
    {
    }

    internal ApplicationRestartService(
        IWindowService windowService,
        AppDataLocation location,
        IApplicationShutdown shutdown,
        IBatchQueueProcessor batchProcessor,
        TimeSpan shutdownTimeout,
        Action<ProcessStartInfo> startProcess,
        Action exit,
        ILogger logger)
    {
        _windowService = windowService;
        _location = location;
        _shutdown = shutdown;
        _batchProcessor = batchProcessor;
        _shutdownTimeout = shutdownTimeout;
        _startProcess = startProcess;
        _exit = exit;
        _logger = logger;
    }

    public async Task<bool> ConfirmRestartAsync(string message)
    {
        var result = await _windowService.ShowConfirmAsync(Resources.Settings_RestartConfirm_Title, message);
        return result == true && await _windowService.ConfirmOpenWorkAsync();
    }

    public async Task<bool> PrepareLibraryChangeAsync()
    {
        if (!await _windowService.ConfirmOpenWorkAsync())
            return false;

        await _batchProcessor.CancelBatchAsync();
        _windowService.CloseGuardedWindows();
        return true;
    }

    public bool IsRestarting { get; private set; }

    public async Task RestartAsync(ShutdownLibraryWork libraryWork)
    {
        IsRestarting = true;
        _logger.Warning("Restart: shutting down in order (written for the library: {LibraryWork})", libraryWork);

        var shutdown = _shutdown.RunAsync(libraryWork);
        try
        {
            if (await Task.WhenAny(shutdown, Task.Delay(_shutdownTimeout)) == shutdown)
                await shutdown;
            else
                _logger.Warning("Restart: the shutdown did not finish within {Timeout} — restarting anyway", _shutdownTimeout);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Restart: the shutdown failed — restarting anyway");
        }

        // Spawned after the shutdown, not before: the replacement waits only a short while for the instance lock,
        // which this process holds until it exits.
        var startInfo = BuildRelaunch(Environment.ProcessPath, _location);
        if (startInfo is not null)
        {
            try
            {
                _startProcess(startInfo);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "ApplicationRestartService: failed to spawn the replacement process");
            }
        }

        _exit();
    }

    private static void ExitLifetime()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
        else
            Environment.Exit(0);
    }

    /// <summary>The command line of the replacement process, or null when this process's executable is unknown.</summary>
    internal static ProcessStartInfo? BuildRelaunch(string? executablePath, AppDataLocation location)
    {
        if (string.IsNullOrEmpty(executablePath))
            return null;

        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add(SingleInstanceGate.RelaunchArgument);

        // A restart must land in the same data directory. Dropping it would reopen the default
        // library instead — silently, and under a different instance lock.
        if (location.IsOverride)
        {
            startInfo.ArgumentList.Add(DataDirectoryOption.Argument);
            startInfo.ArgumentList.Add(location.FolderPath);
        }

        return startInfo;
    }
}
