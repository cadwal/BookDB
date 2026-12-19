using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Desktop.Companion;
using BookDB.Desktop.Library;
using BookDB.Desktop.Shell;
using BookDB.Desktop.Windows;
using BookDB.Logic.Cataloguing;
using BookDB.Logic.Library;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace BookDB.Desktop.Startup;

/// <inheritdoc />
public sealed class ApplicationShutdown : IApplicationShutdown
{
    /// <summary>
    /// How long each step of a shutdown, and the disposal after it, may take before it is left behind (*judged*).
    /// </summary>
    internal static readonly TimeSpan StepBudget = TimeSpan.FromSeconds(3);

    /// <summary>How long saving the window's settings may take, on a server that may be down (*judged*).</summary>
    private static readonly TimeSpan SettingsBudget = TimeSpan.FromSeconds(5);

    /// <summary>When the auto-backup is asked to stop (*judged*). An archive being written is finished all the same.</summary>
    private static readonly TimeSpan BackupBudget = TimeSpan.FromSeconds(10);

    // Resolved at run time, not injected: the main window's view model reaches the restart service, which
    // reaches this.
    private readonly IServiceProvider _services;
    private readonly object _gate = new();
    private Task? _running;

    public ApplicationShutdown(IServiceProvider services)
    {
        _services = services;
    }

    public Task RunAsync(ShutdownLibraryWork libraryWork)
    {
        // Set before the work begins: closing a window can ask for a shutdown again, from inside this one.
        var started = new TaskCompletionSource<Task>();
        lock (_gate)
        {
            if (_running is not null)
                return _running;
            _running = started.Task.Unwrap();
        }
        started.SetResult(RunCoreAsync(libraryWork));
        return _running;
    }

    private async Task RunCoreAsync(ShutdownLibraryWork libraryWork)
    {
        Log.Warning("Shutdown initiated");

        var windowService = _services.GetRequiredService<IWindowService>();
        windowService.CloseAllSecondaryWindows();

        var viewModel = _services.GetRequiredService<MainWindowViewModel>();

        if (!viewModel.LibraryOpened)
            libraryWork = ShutdownLibraryWork.Nothing;
        Log.Information("Shutdown: written for the library: {LibraryWork}", libraryWork);

        if (libraryWork != ShutdownLibraryWork.Nothing)
            await PersistSettingsAsync(viewModel);
        if (libraryWork == ShutdownLibraryWork.SettingsAndBackup)
            await AutoBackupIfDueAsync(windowService);

        var companion = _services.GetRequiredService<CompanionHostManager>();
        var batchProcessor = _services.GetRequiredService<BatchQueueProcessor>();
        var host = _services.GetService<IHost>();

        // A step that overruns is left behind rather than ending the process here: the lifetime still shuts
        // down, Program still releases the instance lock and flushes the log, and its final exit means a
        // thread left running cannot keep the process alive.
        await ShutdownSteps.RunAsync(
            [
                // The companion listener first, so its socket is released before the process exits.
                ("the companion listener", _ => companion.DisposeAsync().AsTask()),
                ("the batch queue", batchProcessor.StopAsync),
                ("the hosted services", cancellationToken => host?.StopAsync(cancellationToken) ?? Task.CompletedTask),
            ],
            StepBudget);
    }

    /// <summary>
    /// Best-effort with a short timeout: the active database may be a server that is down at exit, and a failed
    /// save must never block the shutdown.
    /// </summary>
    private static async Task PersistSettingsAsync(MainWindowViewModel viewModel)
    {
        using var budget = new CancellationTokenSource(SettingsBudget);
        try
        {
            await viewModel.PersistSettingsAsync(budget.Token);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Persisting settings on shutdown failed — proceeding");
        }
    }

    /// <summary>
    /// Auto-backup on close — only when one is configured AND actually due (data changed this session or the
    /// recency window lapsed).
    /// </summary>
    private async Task AutoBackupIfDueAsync(IWindowService windowService)
    {
        using var backupCts = new CancellationTokenSource(BackupBudget);
        try
        {
            var backupService = _services.GetRequiredService<IBackupService>();
            if (await backupService.ShouldAutoBackupAsync(backupCts.Token))
            {
                // Show a status window and run the backup off the UI thread so the indicator keeps animating.
                var backupProgress = windowService.ShowBackupProgressWindow();
                try
                {
                    await Task.Run(
                        () => backupService.AutoBackupIfEnabledAsync(backupCts.Token, BackupProgressLocalizer.Localizing(backupProgress)),
                        backupCts.Token);
                }
                finally
                {
                    backupProgress.Close();
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Auto-backup failed on shutdown — proceeding");
        }
    }
}
