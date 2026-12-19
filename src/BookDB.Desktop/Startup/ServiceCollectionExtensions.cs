using System;
using BookDB.Companion.Host.Devices;
using BookDB.Companion.Host.Hosting;
using BookDB.Companion.Host.Pairing;
using BookDB.Contracts;
using BookDB.Data;
using BookDB.Data.Interfaces;
using BookDB.Data.MySql;
using BookDB.Data.PostgreSQL;
using BookDB.Data.Sqlite;
using BookDB.Desktop.Books;
using BookDB.Desktop.Cataloguing;
using BookDB.Desktop.Companion;
using BookDB.Desktop.Import;
using BookDB.Desktop.Library;
using BookDB.Desktop.Loans;
using BookDB.Desktop.Lookups;
using BookDB.Logic.Books;
using BookDB.Logic.Cataloguing;
using BookDB.Logic.Companion;
using BookDB.Logic.Lookups;
using BookDB.MetadataSources.Services;
using BookDB.MetadataSources.Sources;
using BookDB.Models.Configuration;
using BookDB.Models.Progress;
using BookDB.Security;
using BookDB.Desktop.Windows;
using BookDB.Desktop.UpdateCheck;
using BookDB.Desktop.Settings;
using BookDB.Desktop.Shell;
using BookDB.Desktop.Statistics;
using BookDB.Models.Interfaces;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Serilog;

namespace BookDB.Desktop.Startup;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddBookDbDataServices(
        this IServiceCollection services, AppSettings appSettings, AppDataLocation location)
    {
        services.AddSingleton(appSettings);

        switch (appSettings.Backend)
        {
            case DatabaseBackend.Sqlite:
                services.AddSqliteProvider(appSettings.ConnectionString, location.MaintenanceBackupsFolderPath);
                break;
            case DatabaseBackend.PostgreSql:
                services.AddPostgresProvider(appSettings.ConnectionString);
                break;
            case DatabaseBackend.MySql:
                services.AddMySqlProvider(appSettings.ConnectionString);
                break;
            default:
                throw new NotSupportedException(
                    $"Database backend '{appSettings.Backend}' is not supported yet.");
        }

        // Probes the OS credential store once and registers the result (real or null-object) plus the
        // availability the Settings UI reads to enable/disable the remote-backend options. The Settings UI
        // only shows a generic "no credential store" message, so the log carries the real cause (e.g.
        // libsecret missing, no Secret Service on the session bus). Warning, not Error — the app runs fine
        // on SQLite without a credential store.
        var (secretStore, secretStoreAvailability) = SecretStoreFactory.Create();
        if (!secretStoreAvailability.IsAvailable)
            Log.Warning("OS credential store unavailable — remote-database passwords cannot be stored: {Reason}",
                secretStoreAvailability.UnavailableReason);
        services.AddSingleton(secretStore);
        services.AddSingleton(secretStoreAvailability);
        // Backend-independent: a user on one backend must be able to test a remote server before switching to it.
        services.AddSingleton<IPostgresConnectionProber, PostgresConnectionProber>();
        services.AddSingleton<IMySqlConnectionProber, MySqlConnectionProber>();
        services.AddBookDbData();
        return services;
    }

    public static IServiceCollection AddBookDbDesktopServices(
        this IServiceCollection services, AppDataLocation location)
    {
        services.AddSingleton(location);

        // Startup-progress channel: the splash ViewModel subscribes and DatabaseStartupService
        // (BookDB.Data) reports migration sub-progress into it. Singleton so they share one instance.
        services.AddSingleton<IStartupProgressReporter, StartupProgressReporter>();
        services.AddSingleton<IFileSystemService, FileSystemService>();
        services.AddSingleton<IReleaseNotesService, ReleaseNotesService>();
        services.AddSingleton<IShortcutService, ShortcutService>();

        // Weekly update check: channel detection + per-machine state + channel-picked version source.
        services.AddSingleton<IInstallChannelProvider, InstallChannelProvider>();
        services.AddHttpClient<GitHubReleaseVersionSource>();
        services.AddSingleton<WingetVersionSource>();
        services.AddSingleton<IUpdateCheckStateStore>(sp =>
            new UpdateCheckStateStore(
                location.UpdateCheckStatePath,
                sp.GetRequiredService<ILogger<UpdateCheckStateStore>>()));
        services.AddSingleton<IUpdateCheckService>(sp =>
        {
            var assemblyVersion = typeof(AboutWindowViewModel).Assembly.GetName().Version;
            var current = assemblyVersion is not null
                ? new UpdateVersion(assemblyVersion.Major, assemblyVersion.Minor, assemblyVersion.Build)
                : new UpdateVersion(0, 0, 0);
            return new UpdateCheckService(
                current,
                sp.GetRequiredService<IInstallChannelProvider>(),
                () => sp.GetRequiredService<IBootstrapConfigService>().Load().UpdateCheckEnabled,
                sp.GetRequiredService<IUpdateCheckStateStore>(),
                channel => channel == InstallChannel.Winget
                    ? sp.GetRequiredService<WingetVersionSource>()
                    : sp.GetRequiredService<GitHubReleaseVersionSource>(),
                () => DateTimeOffset.UtcNow,
                sp.GetRequiredService<ILogger<UpdateCheckService>>());
        });

        services.AddSingleton<IWindowService, WindowService>();
        services.AddSingleton<IRecatalogFlowService, RecatalogFlowService>();
        services.AddSingleton<IBatchReviewRunner, BatchReviewRunner>();
        services.AddSingleton<IRemoteWriteGuard, RemoteWriteGuard>();
        services.AddSingleton<IMigrationTargetBuilder, MigrationTargetBuilder>();
        services.AddSingleton<LibraryBackupCoordinator>();
        services.AddSingleton<IApplicationShutdown, ApplicationShutdown>();
        services.AddSingleton<IApplicationRestartService, ApplicationRestartService>();
        // IFilePickerService uses TopLevel which requires the visual tree to be attached.
        // The factory is deferred: TopLevel is resolved on first picker call (not at DI construction),
        // by which time the MainWindow is shown and TopLevel is available.
        services.AddSingleton<IFilePickerService>(sp =>
            new FilePickerService(() =>
            {
                var mainWindow = sp.GetRequiredService<MainWindow>();
                return Avalonia.Controls.TopLevel.GetTopLevel(mainWindow)
                    ?? throw new InvalidOperationException(
                        "TopLevel is null — file picker called before window attached.");
            }));
        services.AddSingleton<IClipboardService>(sp =>
            new ClipboardService(() =>
            {
                var mainWindow = sp.GetRequiredService<MainWindow>();
                return Avalonia.Controls.TopLevel.GetTopLevel(mainWindow)?.Clipboard;
            }));
        services.AddSingleton<FilterPanelViewModel>(sp =>
            new FilterPanelViewModel(
                sp.GetRequiredService<IMessenger>(),
                sp.GetRequiredService<IBookService>(),
                sp.GetRequiredService<IBookSearchService>(),
                sp.GetRequiredService<ISettingsService>(),
                sp.GetRequiredService<IWindowService>()));
        services.AddHttpClient<CoverFetchService>(client => BookDbUserAgent.ApplyTo(client)).AddStandardResilienceHandler();
        // CoverFetchService uses a typed HttpClient from IHttpClientFactory.
        // Registering it as singleton via factory ensures the typed HttpClient is used,
        // not an unrelated HttpClient from a plain singleton registration.
        services.AddSingleton<CoverFetchService>(sp =>
        {
            var httpClientFactory = sp.GetRequiredService<System.Net.Http.IHttpClientFactory>();
            var http = httpClientFactory.CreateClient(nameof(CoverFetchService));
            return new CoverFetchService(http);
        });
        services.AddSingleton<ICoverFetcher>(sp =>
            sp.GetRequiredService<CoverFetchService>());

        AddCompanion(services);
        return services;
    }

    private static void AddCompanion(IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton<IDeviceRegistry>(sp =>
        {
            var directory = CompanionPaths.CompanionDirectory(sp.GetRequiredService<AppDataLocation>().ConfigPath);
            return new DeviceRegistry(directory, sp.GetRequiredService<TimeProvider>());
        });
        services.AddSingleton<IPairingService>(sp =>
            new PairingService(sp.GetRequiredService<IDeviceRegistry>(), sp.GetRequiredService<TimeProvider>()));

        services.AddSingleton<ICompanionPreviewService>(sp => new CompanionPreviewService(
            sp.GetRequiredService<IBookMetadataService>(),
            sp.GetRequiredService<IBookService>(),
            sp.GetRequiredService<IMetadataLookupService>(),
            CompanionTimings.PreviewLookupBudget));
        services.AddSingleton(sp => new CompanionLibrary(
            sp.GetRequiredService<ICompanionPreviewService>(),
            sp.GetRequiredService<ICompanionBrowseService>(),
            sp.GetRequiredService<ICompanionIntakeService>(),
            sp.GetRequiredService<ICompanionQueueStatusService>()));

        services.AddSingleton(sp => new CompanionDiagnostics(
            sp.GetRequiredService<AppDataLocation>().CompanionLogPath,
            sp.GetRequiredService<IBootstrapConfigService>().Load().Companion.DiagnosticsEnabled));
        services.AddSingleton<CompanionHostManager>();
        services.AddSingleton<ICompanionConfig>(sp => sp.GetRequiredService<CompanionHostManager>());
        services.AddSingleton<ICompanionStatusReporter>(sp => sp.GetRequiredService<CompanionHostManager>());
    }

    public static IServiceCollection AddBookDbViewModels(this IServiceCollection services)
    {
        services.AddTransient<ImportWizardViewModel>();
        services.AddTransient<ReaderwareDbImportViewModel>();
        services.AddTransient<ManageLookupsViewModel>();
        services.AddTransient<SettingsWindowViewModel>();
        services.AddTransient<MaintenanceActivity>();
        services.AddTransient<MoveLibraryViewModel>();
        services.AddTransient(serviceProvider =>
        {
            var activity = serviceProvider.GetRequiredService<MaintenanceActivity>();
            return ActivatorUtilities.CreateInstance<MaintenanceViewModel>(
                serviceProvider,
                activity,
                ActivatorUtilities.CreateInstance<MoveLibraryViewModel>(serviceProvider, activity),
                ActivatorUtilities.CreateInstance<CurrenciesViewModel>(serviceProvider, activity));
        });
        services.AddTransient<DevicesViewModel>();
        services.AddTransient<CompanionDiagnosticsViewModel>();
        services.AddTransient<PairingDialogViewModel>();
        services.AddTransient<StatisticsWindowViewModel>();
        services.AddTransient<HelpWindowViewModel>();
        services.AddTransient<CsvColumnPickerViewModel>();
        services.AddTransient<PrintDialogViewModel>();
        services.AddTransient<MergeTargetPickerViewModel>();
        services.AddTransient<BatchQueueWindowViewModel>();
        services.AddTransient<NotIdentifiedWindowViewModel>();
        services.AddTransient<LookupWizardViewModel>(sp =>
            new LookupWizardViewModel(
                sp.GetRequiredService<IWindowService>(),
                sp.GetRequiredService<IFilePickerService>()));
        services.AddTransient<MergeReviewViewModel>();
        services.AddTransient<AdvancedSearchViewModel>();
        services.AddTransient<AddBookDialogViewModel>();
        services.AddTransient<AddBookIdentifyViewModel>();
        services.AddTransient<FullDetailsWindowViewModel>();
        services.AddTransient<BulkEditViewModel>();
        services.AddTransient<CheckOutDialogViewModel>();
        services.AddTransient<ManageBorrowersViewModel>();
        services.AddTransient<SplashViewModel>();
        services.AddSingleton<BookListViewModel>();
        services.AddSingleton<BookListThumbnailLoader>();
        services.AddSingleton<BookDetailViewModel>();
        services.AddSingleton<CollectionSelectorViewModel>();
        services.AddSingleton<MainWindowViewModel>();
        return services;
    }

    public static IServiceCollection AddBookDbViews(this IServiceCollection services)
    {
        services.AddSingleton<FilterPanelView>();
        services.AddSingleton<BookListView>();
        services.AddSingleton<BookDetailView>();
        services.AddSingleton<CollectionSelectorView>();
        services.AddTransient<SplashWindow>();
        services.AddSingleton<MainWindow>();
        return services;
    }
}
