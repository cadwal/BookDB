using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using Avalonia;
using BookDB.Desktop.Startup;
using Serilog;

namespace BookDB.Desktop;

[ExcludeFromCodeCoverage(Justification = "The process entry point: it runs only as the real executable, exits the process and owns the instance lock. Its parts, AppDataLocation, DataDirectoryOption and SingleInstanceGate, are tested on their own.")]
internal sealed class Program
{
    /// <summary>The single-instance gate for this process; consumed by <see cref="App"/> to wire window activation.</summary>
    internal static SingleInstanceGate? InstanceGate { get; private set; }

    /// <summary>Where this process keeps its files, resolved once; consumed by <see cref="App"/> to build the host.</summary>
    internal static AppDataLocation? DataLocation { get; private set; }

    /// <summary>
    /// How long a relaunch waits for the outgoing instance's lock (*judged*: that instance has shut down before it
    /// starts this one, and has only its windows to close and its services to dispose of).
    /// </summary>
    private static readonly TimeSpan RelaunchLockWait = TimeSpan.FromSeconds(10);

    [STAThread]
    public static void Main(string[] args)
    {
        // Before the gate: the lock and its pipe are derived from the data directory, so two builds pointed
        // at different directories are different instances rather than rivals.
        AppDataLocation location;
        try
        {
            location = AppDataLocation.Resolve(args, Environment.GetEnvironmentVariable);
            if (location.IsOverride)
                DataDirectoryOption.EnsureUsable(location.FolderPath);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            Environment.Exit(2);
            return;
        }

        // A relaunch waits for the outgoing instance to release the lock, rather than deferring to it and exiting.
        var isRelaunch = Array.Exists(args, a => string.Equals(a, SingleInstanceGate.RelaunchArgument, StringComparison.OrdinalIgnoreCase));
        var gate = SingleInstanceGate.TryAcquire(
            location.FolderPath,
            isRelaunch ? RelaunchLockWait : default);
        if (!gate.IsPrimary)
        {
            LogInstanceGateDeferred(location, isRelaunch);
            gate.Dispose();
            return;
        }

        InstanceGate = gate;
        DataLocation = location;

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            AppHost.HandleUnhandledException(e.ExceptionObject as Exception, location);

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            AppHost.HandleUnobservedTaskException(e.Exception);
            e.SetObserved();
        };

        int exitCode;
        try
        {
            exitCode = BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            gate.Dispose();
        }

        // On Linux, Avalonia's DBus teardown races the stopped dispatcher once the main loop ends
        // (AvaloniaUI/Avalonia#19523): a TaskCanceledException escapes an async void on a worker thread and
        // the runtime prints an unhandled-exception banner no handler can suppress. Every shutdown task has
        // already run (AppHost.ShutdownAsync, host stop, instance-lock release) — exit now instead of letting
        // the runtime teardown open the race window.
        Log.CloseAndFlush();
        Environment.Exit(exitCode);
    }

    // Log.Logger isn't configured until AppHost.Build runs, which this exit path never reaches, so a
    // throwaway file logger captures the outcome. A relaunch landing here means the restart failed: the
    // outgoing instance never released the lock within the wait window.
    private static void LogInstanceGateDeferred(AppDataLocation location, bool isRelaunch)
    {
        try
        {
            using var logger = new LoggerConfiguration()
                .WriteTo.File(
                    location.RollingLogPath,
                    rollingInterval: RollingInterval.Day,
                    outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}",
                    shared: true)
                .CreateLogger();

            if (isRelaunch)
                logger.Warning("Relaunch could not acquire the single-instance lock in time; the outgoing instance is still running and the restart did not complete.");
            else
                logger.Information("Another instance is already running; deferring to it and exiting.");
        }
        catch
        {
            // Diagnostics must never block exit.
        }
    }

    private static AppBuilder BuildAvaloniaApp()
    {
        GC.KeepAlive(typeof(Avalonia.Svg.Skia.SvgImageExtension).Assembly);
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
    }
}
