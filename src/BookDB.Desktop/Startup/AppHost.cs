using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using BookDB.Data;
using BookDB.Data.Interfaces;
using BookDB.Data.MySql;
using BookDB.Data.PostgreSQL;
using BookDB.Desktop.Companion;
using BookDB.Logic.Cataloguing;
using BookDB.Logic.Library;
using BookDB.Logic.Output;
using BookDB.Models.Configuration;
using BookDB.Models.Progress;
using BookDB.Security;
using BookDB.Desktop.Library;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Theming;
using BookDB.Desktop.Shell;
using BookDB.Logic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using System.Globalization;
using System.Reflection;
using Microsoft.Data.Sqlite;

namespace BookDB.Desktop.Startup;

public sealed class AppHost : IAsyncDisposable
{
    /// <summary>Every writer to the rolling log formats lines alike, the companion's diagnostics included.</summary>
    private const string LogOutputTemplate = "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}";

    private readonly IHost _host;
    private readonly DatabaseBackend _backend;
    // How to probe the configured remote server (null for a local backend). Built per backend in Build() so the
    // probe carries the right options + credential-store password without AppHost holding per-backend fields that
    // would grow with every new backend. Resolves its prober from the host's services at call time.
    private readonly Func<IServiceProvider, CancellationToken, Task<ConnectionProbeResult>>? _probeConnection;

    public IServiceProvider Services => _host.Services;

    /// <summary>True when startup must verify the database is reachable before the host runs (remote backend only).</summary>
    public bool RequiresStartupConnectivityCheck => _backend.IsRemote();

    private AppHost(
        IHost host, DatabaseBackend backend,
        Func<IServiceProvider, CancellationToken, Task<ConnectionProbeResult>>? probeConnection)
    {
        _host = host;
        _backend = backend;
        _probeConnection = probeConnection;
        CurrentServices = host.Services;
    }

    // Set once the host is built so the static unhandled-exception backstop can resolve the connection monitor.
    private static IServiceProvider? CurrentServices { get; set; }

    /// <summary>
    /// If the exception is a dropped remote-DB connection, report it to the status-bar monitor and return true so
    /// the caller can keep the app alive instead of treating it as fatal. Many interactive DB calls (backup
    /// pre-reads, print preset saves, library move, etc.) are not individually guarded; this is the backstop that
    /// turns a connection loss into the same non-fatal status-indicator UX as the explicitly guarded paths.
    /// </summary>
    internal static bool TryReportConnectionLoss(Exception? ex)
    {
        if (ex is null || CurrentServices is null)
            return false;
        var classifier = CurrentServices.GetService<IConnectionFailureClassifier>();
        var monitor = CurrentServices.GetService<IConnectionHealthMonitor>();
        if (classifier is null || monitor is null || !classifier.IsConnectionLoss(ex))
            return false;
        // Breadcrumb (Warning so it reaches the file sink): the unguarded interactive paths (print, backup
        // pre-reads, library move) surface their connection loss here, so this records the exact exception that
        // tripped the status-bar indicator for later diagnosis.
        Log.Warning(
            "Remote connection loss reported to health monitor ({ExceptionType} / inner {InnerType}): {Detail}",
            ex.GetType().Name, ex.InnerException?.GetType().Name ?? "none", ex.Message);
        monitor.ReportConnectionFailure();
        return true;
    }

    /// <summary>One-shot reachability probe for the configured remote server, using the same options and
    /// credential-store password the live connection uses. Only valid when
    /// <see cref="RequiresStartupConnectivityCheck"/>.</summary>
    public Task<ConnectionProbeResult> ProbeConnectionAsync(CancellationToken ct = default) =>
        _probeConnection is null
            ? throw new InvalidOperationException(
                "ProbeConnectionAsync is only valid for a remote backend (RequiresStartupConnectivityCheck).")
            : _probeConnection(_host.Services, ct);

    /// <summary>
    /// Builds the host over the files in <paramref name="location"/>: reads its <c>config.json</c>, writing one
    /// on a first run, and composes the services for the backend it names. Nothing here connects to a database.
    /// </summary>
    public static AppHost Build(AppDataLocation location)
    {
        Directory.CreateDirectory(location.FolderPath);

        var configPath = location.ConfigPath;
        var defaultSqlitePath = location.LibraryPath;

        var config = LoadOrCreateBootstrapConfig(configPath, defaultSqlitePath);

        var backend = ParseBackend(config.Backend);

        // SQLite keeps a local file path; a remote backend builds its connection string from the config.json
        // server parameters. The password is not stored in config.json — the credential store supplies it
        // (until then it is omitted, which is sufficient for a passwordless/trust-auth server). The backend
        // selects which options block (Postgres / MySql) and connection-string factory to use.
        string? sqliteLibraryPath = null;
        string connectionString;
        string dbDescriptor;
        Func<IServiceProvider, CancellationToken, Task<ConnectionProbeResult>>? probeConnection = null;
        if (backend.IsRemote())
        {
            var (secretStore, _) = SecretStoreFactory.Create();
            if (backend == DatabaseBackend.MySql)
            {
                var options = config.MySql;
                var password = secretStore.Get(options.AccountKey);
                connectionString = MySqlConnectionStringFactory.Build(options, password);
                dbDescriptor = MySqlConnectionStringFactory.Sanitize(connectionString);
                probeConnection = (services, ct) =>
                    services.GetRequiredService<IMySqlConnectionProber>().ProbeAsync(options, password, ct);
            }
            else
            {
                var options = config.Postgres;
                var password = secretStore.Get(options.AccountKey);
                connectionString = PostgresConnectionStringFactory.Build(options, password);
                dbDescriptor = PostgresConnectionStringFactory.Sanitize(connectionString);
                probeConnection = (services, ct) =>
                    services.GetRequiredService<IPostgresConnectionProber>().ProbeAsync(options, password, ct);
            }
        }
        else
        {
            // SQLite is always the canonical library file at the default location — it is never a
            // configurable path (copies come from backups).
            sqliteLibraryPath = defaultSqlitePath;
            connectionString = $"Data Source={sqliteLibraryPath}";
            dbDescriptor = sqliteLibraryPath;
        }

        // Read before the UI language replaces it: an English UI runs under the neutral "en", which has no region
        var operatingSystemRegion = new OperatingSystemRegion(CultureInfo.CurrentCulture.Name);
        ApplyCultureBootstrap(config);

        var levelSwitch = ApplyLogLevelBootstrap(config);

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.ControlledBy(levelSwitch)
            .WriteTo.File(
                location.RollingLogPath,
                rollingInterval: RollingInterval.Day,
                outputTemplate: LogOutputTemplate,
                shared: true)
            .WriteTo.Console()
            .CreateLogger();

        var flavour = ApplyThemeBootstrap(config);

        var version = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion ?? "unknown";
        Log.Warning("Application started {Version} — Backend: {Backend} — DB: {DbDescriptor} — Culture: {Culture} — Theme: {Theme}",
            version, backend, dbDescriptor, CultureInfo.CurrentUICulture.Name, flavour);

        var appSettings = new AppSettings
        {
            Backend = backend,
            SqliteLibraryPath = sqliteLibraryPath,
            ConfigPath = configPath,
            ConnectionString = connectionString
        };

        var host = Host.CreateDefaultBuilder()
            .UseSerilog()
            .ConfigureServices(services =>
            {
                services.AddSingleton<IBootstrapConfigService>(_ => new BootstrapConfigService(configPath));
                services.AddSingleton(operatingSystemRegion);
                services.AddBookDbDataServices(appSettings, location);
                services.AddBookDbLogicServices();
                services.AddBookDbDesktopServices(location);
                services.AddBookDbViewModels();
                services.AddBookDbViews();
            })
            .Build();

        return new AppHost(host, backend, probeConnection);
    }

    public async Task<MainWindow> StartAsync()
    {
        var progress = _host.Services.GetRequiredService<IStartupProgressReporter>();
        progress.Report(StartupStage.Initializing);

        // QuestPDF Community license — must be set before any Document.Create() call.
        // Routed through IPrintService.InitializeLicense() to keep QuestPDF confined to BookDB.Logic.
        var printService = _host.Services.GetRequiredService<IPrintService>();
        printService.InitializeLicense();

        // Runs DatabaseStartupService (DbUp migrations), which reports its own sub-progress
        // and offloads the blocking upgrade to a background thread.
        await _host.StartAsync();

        progress.Report(StartupStage.LoadingLibrary);
        var viewModel = _host.Services.GetRequiredService<MainWindowViewModel>();
        await viewModel.InitializeAsync();

        // Startup: clean up old completed items (>7 days) and reload any Pending items
        // that survived a previous shutdown. Processing items from a crashed session
        // are reset to Pending inside ReloadPendingFromDatabaseAsync.
        progress.Report(StartupStage.RestoringSession);
        var batchQueueService = _host.Services.GetRequiredService<BatchQueueService>();
        var batchProcessor = _host.Services.GetRequiredService<BatchQueueProcessor>();
        await batchQueueService.CleanupOldCompletedAsync();
        var pendingItems = await batchProcessor.ReloadPendingFromDatabaseAsync();
        if (pendingItems.Count > 0)
            _ = batchProcessor.EnqueueAsync(pendingItems);

        // Bring the companion host up if the user left it enabled. A failure to bind is surfaced in
        // Settings, never fatal to startup.
        try
        {
            await _host.Services.GetRequiredService<CompanionHostManager>().StartupAsync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Companion host startup failed — continuing without it");
        }

        progress.Report(StartupStage.Finishing);
        return _host.Services.GetRequiredService<MainWindow>();
    }

    /// <summary>The orderly shutdown of a close.</summary>
    public Task ShutdownAsync(ShutdownLibraryWork libraryWork = ShutdownLibraryWork.SettingsAndBackup) =>
        _host.Services.GetRequiredService<IApplicationShutdown>().RunAsync(libraryWork);

    public async ValueTask DisposeAsync()
    {
        if (_host is IAsyncDisposable asyncDisposable)
            await asyncDisposable.DisposeAsync();
        else
            _host.Dispose();
    }

    /// <summary>
    /// Disposes the container, and with it every singleton, once the windows are gone. Called from the
    /// lifetime's <c>Exit</c>, on the UI thread: the disposal runs on the pool so nothing it awaits can wait on
    /// that thread, and the wait is bounded so a disposal that hangs cannot hold the exit.
    /// </summary>
    internal void DisposeAtExit()
    {
        try
        {
            if (!Task.Run(() => DisposeAsync().AsTask()).Wait(ApplicationShutdown.StepBudget))
                Log.Warning("Shutdown: disposing the services did not finish within {Budget} — exiting anyway", ApplicationShutdown.StepBudget);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Shutdown: disposing the services failed — exiting anyway");
        }
    }

    /// <summary>
    /// Loads the bootstrap config from <paramref name="configPath"/>. On first run (no file), seeds the
    /// three pre-DI settings once from the existing SQLite Settings table when a library is present (the
    /// v1→v2 upgrade), then writes the file so it is authoritative from then on.
    /// </summary>
    internal static BootstrapConfig LoadOrCreateBootstrapConfig(string configPath, string sqliteDbPath)
    {
        var existing = BootstrapConfig.Load(configPath);
        if (existing is not null)
        {
            return existing;
        }

        var config = new BootstrapConfig();
        SeedSettingsFromSqlite(config, sqliteDbPath);
        config.Save(configPath);
        return config;
    }

    /// <summary>
    /// One-time v1→v2 upgrade: copies Language/UiTheme/LogLevel from the legacy SQLite Settings key/value
    /// table into <paramref name="config"/>. The Settings rows are left in place; config.json is the store
    /// from now on. Best-effort — a missing file or Settings table leaves the defaults untouched.
    /// </summary>
    internal static void SeedSettingsFromSqlite(BootstrapConfig config, string sqliteDbPath)
    {
        if (!File.Exists(sqliteDbPath))
        {
            return;
        }

        try
        {
            using var conn = new SqliteConnection($"Data Source={sqliteDbPath}");
            conn.Open();
            config.Language = ReadSettingValue(conn, "Language") ?? config.Language;
            config.UiTheme  = ReadSettingValue(conn, "UiTheme")  ?? config.UiTheme;
            config.LogLevel = ReadSettingValue(conn, "LogLevel") ?? config.LogLevel;
        }
        catch
        {
            // Settings table may not exist yet on a partially-initialised DB — keep defaults.
        }
    }

    private static string? ReadSettingValue(SqliteConnection openConnection, string key)
    {
        using var cmd = openConnection.CreateCommand();
        cmd.CommandText = "SELECT Value FROM Settings WHERE Key = @key";
        cmd.Parameters.AddWithValue("@key", key);
        var scalar = cmd.ExecuteScalar();
        return scalar is DBNull or null ? null : (string)scalar;
    }

    /// <summary>
    /// Maps the open <see cref="BootstrapConfig.Backend"/> string to the typed enum; an unknown or absent
    /// value falls back to <see cref="DatabaseBackend.Sqlite"/> (unsupported on this build).
    /// </summary>
    internal static DatabaseBackend ParseBackend(string? backend)
        => Enum.TryParse(backend, ignoreCase: true, out DatabaseBackend parsed)
            ? parsed
            : DatabaseBackend.Sqlite;

    internal static void ApplyCultureBootstrap(BootstrapConfig config)
    {
        var stored = config.Language;

        if (stored is null)
        {
            var assemblyDir = Path.GetDirectoryName(
                Assembly.GetExecutingAssembly().Location) ?? "";
            stored = TranslationsFor(CultureInfo.CurrentUICulture).FirstOrDefault(code =>
                File.Exists(Path.Combine(assemblyDir, code, "BookDB.Desktop.resources.dll"))) ?? "en";
        }

        // Guard: an invalid/malicious culture code must not crash startup.
        try
        {
            var culture = new CultureInfo(stored);
            Thread.CurrentThread.CurrentUICulture = culture;
            Thread.CurrentThread.CurrentCulture   = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            CultureInfo.DefaultThreadCurrentCulture   = culture;
        }
        catch (CultureNotFoundException)
        {
            // Stored code is invalid — fall back silently; default culture ("en") remains.
        }
    }

    /// <summary>The translations that could serve a culture, best first: its own, then its parents'. Portuguese has no
    /// translation of its own, only the Brazilian and the European. The bare language is taken as Brazilian, as
    /// CLDR does, and every other country's as European.</summary>
    private static IEnumerable<string> TranslationsFor(CultureInfo culture)
    {
        for (var candidate = culture; candidate.Name.Length > 0; candidate = candidate.Parent)
            yield return candidate.Name;

        if (culture.TwoLetterISOLanguageName == "pt")
            yield return culture.Name == "pt" ? "pt-BR" : "pt-PT";
    }

    internal static LoggingLevelSwitch ApplyLogLevelBootstrap(BootstrapConfig config)
    {
        var level = config.LogLevel == "Verbose"
            ? LogEventLevel.Debug
            : LogEventLevel.Warning;   // "Normal", null, or unrecognised

        return new LoggingLevelSwitch(level);
    }

    internal static ThemeFlavour ApplyThemeBootstrap(BootstrapConfig config)
    {
        var flavour = ThemeSettings.Parse(config.UiTheme);
        ThemeApplier.Apply(flavour);
        return flavour;
    }

    internal static void HandleUnhandledException(Exception? ex, AppDataLocation location)
    {
        // A dropped remote DB connection is recoverable — surface it on the status indicator and keep going
        // instead of treating it as a fatal crash.
        if (TryReportConnectionLoss(ex))
            return;

        // The process is exiting anyway — don't log a fatal crash and open the log viewer over it.
        if (IsBenignDBusTeardownError(ex))
        {
            Log.Debug("Suppressed the DBus-teardown TaskCanceledException on exit");
            return;
        }

        try
        {
            Log.Fatal(ex, "Unhandled exception — application terminating");
            Log.CloseAndFlush();
        }
        catch { /* logger itself may have failed — ignore */ }

        ShowFatalErrorDialog(ex, location);
    }

    // Not HandleUnhandledException: a connection lost while the host starts has no status indicator to show it
    // on, so it is reported like any other failure that ends the process.
    internal static void ReportStartupFailure(Exception ex, AppDataLocation location)
    {
        try
        {
            Log.Fatal(ex, "Startup failed — application exiting");
            Log.CloseAndFlush();
        }
        catch { /* logger itself may have failed — ignore */ }

        ShowFatalErrorDialog(ex, location);
    }

    internal static void HandleUnobservedTaskException(Exception? ex)
    {
        // Avalonia's Linux desktop integration (app-menu registrar, status notifier, portals) probes
        // optional DBus services with fire-and-forget calls; desktops that lack a service answer with
        // errors like org.freedesktop.DBus.Error.ServiceUnknown, which surface here unobserved. BookDB
        // itself never talks DBus on a task, so any Tmds.DBus failure on this path is that harmless
        // integration noise — filter it out so it does not spam the log.
        if (IsBenignDesktopDBusError(ex) || IsBenignDBusTeardownError(ex))
            return;

        // A dropped remote DB connection on a background task drives the status indicator, not a log error.
        if (TryReportConnectionLoss(ex))
            return;

        try
        {
            Log.Error(ex, "Unobserved task exception");
        }
        catch { /* ignore */ }
        // Do NOT re-throw — in .NET 6+ re-throwing an UnobservedTaskException crashes the process
    }

    // Matches by exception type, not message: the DBus error text does not always name the failing
    // service (e.g. a bare "The name is not activatable"). Subsumes the former message-based filter for
    // com.canonical.AppMenu.Registrar.
    internal static bool IsBenignDesktopDBusError(Exception? ex)
    {
        if (ex is AggregateException agg)
        {
            foreach (var inner in agg.Flatten().InnerExceptions)
                if (IsBenignDesktopDBusError(inner))
                    return true;
            return false;
        }
        for (var e = ex; e is not null; e = e.InnerException)
            if (e.GetType().FullName?.StartsWith("Tmds.DBus.", StringComparison.Ordinal) == true)
                return true;
        return false;
    }

    // On process exit Avalonia's DBus teardown races the already-stopped dispatcher: Tmds.DBus notifies its
    // observers of the disconnect via a synchronous dispatcher Send, the shut-down dispatcher cancels the
    // operation, and the TaskCanceledException escapes on a worker thread (Wayland sessions;
    // AvaloniaUI/Avalonia#19523). The dispatcher only cancels sends while shutting down, so this signature
    // cannot occur mid-session.
    internal static bool IsBenignDBusTeardownError(Exception? ex)
    {
        if (ex is AggregateException agg)
        {
            foreach (var inner in agg.Flatten().InnerExceptions)
                if (IsBenignDBusTeardownError(inner))
                    return true;
            return false;
        }
        return ex is TaskCanceledException
            && ex.StackTrace?.Contains("Tmds.DBus.Protocol", StringComparison.Ordinal) == true;
    }

    // Avalonia dialogs cannot be used here: the UI thread may be in an unknown state, or not exist yet. The note is
    // opened rather than the log because it is the one file worded in the user's language.
    internal static void ShowFatalErrorDialog(Exception? ex, AppDataLocation location)
    {
        try
        {
            Shell.SystemLauncher.Open(WriteCrashNote(ex, location, Path.GetTempPath()));
        }
        catch { /* last-resort — ignore all errors in the fatal handler */ }
    }

    internal static string WriteCrashNote(Exception? ex, AppDataLocation location, string folderPath)
    {
        var logPath = location.LogPathFor(DateTime.Now);
        var notePath = Path.Combine(folderPath, "bookdb-crash.txt");
        File.WriteAllText(notePath, FatalErrorNote(ex, logPath, File.Exists(logPath)));
        return notePath;
    }

    /// <summary>
    /// The crash note, which lives in the temp directory because the data directory may be what failed.
    /// When there it is, no log was written either, so the note must not send the user to one: it carries the
    /// details itself instead.
    /// </summary>
    internal static string FatalErrorNote(Exception? ex, string logPath, bool logWritten)
    {
        var upgradeFailure = FindUpgradeFailure(ex);
        if (upgradeFailure is not null)
            return UpgradeFailureNote(upgradeFailure);

        return logWritten
            ? string.Format(Resources.Crash_Note_WithLog, logPath, ex?.Message ?? Resources.Crash_Note_UnknownCause)
            : string.Format(Resources.Crash_Note_WithoutLog, logPath, ex?.ToString() ?? Resources.Crash_Note_UnknownCause);
    }

    internal static string UpgradeFailureNote(DatabaseUpgradeFailedException failure)
        => failure.Failure == DatabaseUpgradeFailure.CopyNotWritten
            ? string.Format(Resources.Startup_UpgradeCopyNotWritten, failure.FolderPath, failure.Detail)
            : failure.PreUpgradeCopyPath is null
                ? string.Format(Resources.Startup_UpgradeFailed, failure.Detail)
                : string.Format(Resources.Startup_UpgradeFailedWithCopy, failure.PreUpgradeCopyPath, failure.Detail);

    private static DatabaseUpgradeFailedException? FindUpgradeFailure(Exception? ex)
    {
        if (ex is AggregateException aggregate)
            return aggregate.Flatten().InnerExceptions.Select(FindUpgradeFailure).FirstOrDefault(found => found is not null);
        for (var current = ex; current is not null; current = current.InnerException)
            if (current is DatabaseUpgradeFailedException failure)
                return failure;
        return null;
    }
}
