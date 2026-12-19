using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using BookDB.Desktop.Shell;
using BookDB.Desktop.Startup;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace BookDB.Desktop;

public partial class App : Application
{
    private AppHost? _appHost;

    /// <summary>Set by the headless UI-test harness so app init loads resources/themes (via <see cref="Initialize"/>)
    /// but skips the production startup (AppHost.Build, single-instance gate, splash, connectivity gate, MainWindow).
    /// Tests build their own DI host and create their own windows.</summary>
    public static bool HeadlessTestMode { get; set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override async void OnFrameworkInitializationCompleted()
    {
        if (HeadlessTestMode)
        {
            base.OnFrameworkInitializationCompleted();
            return;
        }

        var location = Program.DataLocation
            ?? throw new InvalidOperationException("The data folder is resolved in Program.Main, before the app starts.");
        _appHost = AppHost.Build(location);
        DataTemplates.Add(new ViewLocator(_appHost.Services));

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Keep the app alive while only the splash is visible (closing the splash before the
            // main window is shown would otherwise trigger an OnLastWindowClose shutdown).
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;

            // Exit is raised on the UI thread with the dispatcher still pumping, on every exit path and after the
            // windows have closed — the moment to dispose the services no window can still reach, and the one
            // safe moment to tear down the DBus connection (see DBusShutdown).
            var appHost = _appHost;
            desktop.Exit += (_, _) =>
            {
                appHost.DisposeAtExit();
                DBusShutdown.DisposeDefaultConnection();
            };

            // The classic desktop lifetime exposes no UnhandledException event (still true on Avalonia 12), so
            // Dispatcher.UIThread.UnhandledException is the UI-thread hook. Wired before StartAsync so the
            // handler is active during startup.
            var windowService = _appHost.Services.GetRequiredService<Windows.IWindowService>();
            var faultReporter = new UiThreadFaultReporter(location, windowService.ShowInfoAsync);
            var exceptionHandler = new UiThreadExceptionHandler(
                () => desktop.MainWindow is not null,
                AppHost.TryReportConnectionLoss,
                faultReporter.Report,
                exception => AppHost.ReportStartupFailure(exception, location),
                () => desktop.Shutdown(1));
            Dispatcher.UIThread.UnhandledException += (_, e) =>
            {
                exceptionHandler.Handle(e.Exception);
                e.Handled = true;   // prevent Avalonia from also crashing the process
            };

            // Show the splash immediately so the user sees feedback while migrations and other
            // heavy startup jobs run. Its ViewModel is already subscribed to the progress reporter.
            var splash = _appHost.Services.GetRequiredService<SplashWindow>();
            splash.Show();

            // Remote backend: verify the server is reachable before the host runs DbUp against it.
            if (_appHost.RequiresStartupConnectivityCheck)
            {
                // The splash is Topmost so it floats over other apps during a normal launch; drop that while we
                // show interactive recovery dialogs, or they would render behind it.
                splash.Topmost = false;
                var connection = await StartupConnection.EstablishAsync(
                    windowService,
                    _appHost.Services.GetRequiredService<Windows.IApplicationRestartService>(),
                    _appHost.ProbeConnectionAsync,
                    splash);
                if (connection == StartupConnectionOutcome.Restarting)
                    return;   // the restart ends this process itself
                if (connection == StartupConnectionOutcome.Quit)
                {
                    splash.Close();
                    desktop.Shutdown();
                    return;
                }
            }

            var sw = Stopwatch.StartNew();
            Shell.MainWindow mainWindow;
            try
            {
                mainWindow = await _appHost.StartAsync();
            }
            catch (Exception ex)
            {
                splash.Close();
                exceptionHandler.FailStartup(ex);
                return;
            }

            // Minimum display time so the splash never flickers on a fast launch.
            var remaining = 500 - (int)sw.ElapsedMilliseconds;
            if (remaining > 0)
                await Task.Delay(remaining);

            // Remote backend only: block if another live client already holds the database.
            if (!await windowService.ShowConnectDialogAsync(splash))
            {
                splash.Close();
                await _appHost.ShutdownAsync(ShutdownLibraryWork.Nothing);   // removes this client's heartbeat row
                desktop.Shutdown();
                return;
            }

            desktop.MainWindow = mainWindow;
            mainWindow.Show();
            splash.Close();

            // A second launch signals this instance over the gate's pipe (off the UI thread); marshal the
            // window-raise back onto the UI thread.
            Program.InstanceGate?.SetActivationHandler(() =>
                Dispatcher.UIThread.Post(() => Shell.WindowActivator.BringToFront(mainWindow)));

            var shutdownInProgress = false;
            desktop.ShutdownRequested += async (_, args) =>
            {
                if (shutdownInProgress) return;
                // Cancel so we can await async shutdown work (auto-backup etc.) before the process exits.
                args.Cancel = true;
                shutdownInProgress = true;
                // Shutdown work must never strand the app open: if it throws (e.g. a remote DB is down while
                // persisting settings), still tear down so the window can close instead of hanging forever.
                try { await _appHost.ShutdownAsync(); }
                catch (Exception ex) { Log.Error(ex, "Shutdown work failed — exiting anyway"); }
                finally { desktop.Shutdown(); }
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
