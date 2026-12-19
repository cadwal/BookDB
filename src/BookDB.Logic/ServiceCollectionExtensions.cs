using System;
using BookDB.Logic.Books;
using BookDB.Logic.Cataloguing;
using BookDB.Logic.Companion;
using BookDB.Logic.Import;
using BookDB.Logic.Library;
using BookDB.Logic.Lookups;
using BookDB.Logic.Output;
using BookDB.MetadataSources.Registration;
using BookDB.Models.Configuration;
using BookDB.MetadataSources.Services;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BookDB.Logic;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddBookDbLogicServices(this IServiceCollection services)
    {
        services.AddSingleton<IMessenger>(WeakReferenceMessenger.Default);
        services.AddSingleton<ILookupService, LookupService>();
        services.AddSingleton(sp => (ISettingsService)sp.GetRequiredService<ILookupService>());
        services.AddSingleton<LookupManagementService>();
        services.AddSingleton<ILookupManagementService>(sp => sp.GetRequiredService<LookupManagementService>());
        services.AddSingleton<BookService>();
        services.AddSingleton<IBookService>(sp => sp.GetRequiredService<BookService>());
        services.AddSingleton<LoanService>();
        services.AddSingleton<ILoanService>(sp => sp.GetRequiredService<LoanService>());
        services.AddSingleton<BorrowerService>();
        services.AddSingleton<IBorrowerService>(sp => sp.GetRequiredService<BorrowerService>());
        services.AddSingleton<BookSearchService>();
        services.AddSingleton<IBookSearchService>(sp => sp.GetRequiredService<BookSearchService>());
        services.AddSingleton<BookImageService>();
        services.AddSingleton<IBookImageService>(sp => sp.GetRequiredService<BookImageService>());
        services.AddSingleton<BookMetadataService>();
        services.AddSingleton<IBookMetadataService>(sp => sp.GetRequiredService<BookMetadataService>());
        services.AddSingleton<BatchQueueService>();
        services.AddSingleton<ICoverCache, BoundedCoverCache>();
        services.AddSingleton<BatchQueueProcessor>();
        services.AddSingleton<IBatchQueueProcessor>(sp => sp.GetRequiredService<BatchQueueProcessor>());
        services.AddScoped<ReaderwareBackupParser>();
        services.AddScoped<IBackupParser, ReaderwareBackupParser>();
        services.AddScoped<ImportService>();
        services.AddScoped<IImportService>(sp => sp.GetRequiredService<ImportService>());
        services.AddScoped<IReaderwareDbExportService, ReaderwareDbExportService>();
        services.AddMetadataSources();
        // Last-registration wins: replaces AddMetadataSources()'s IMetadataLookupService binding.
        services.AddSingleton<MetadataLookupService>();
        services.AddSingleton<IMetadataLookupService, FilteringMetadataLookupService>();
        services.AddSingleton<IStatisticsService, StatisticsService>();
        services.AddSingleton<IBackupService, BackupService>();
        services.AddSingleton<TextNormalizationPass>();
        services.AddSingleton<LibraryCurrencies>();
        services.AddSingleton<IDatabaseMaintenanceService, DatabaseMaintenanceService>();
        services.AddSingleton<ICsvExportService, CsvExportService>();
        services.AddSingleton<IPrintService, PrintService>();

        services.TryAddSingleton(TimeProvider.System);
        // A host that knows the operating system's culture registers it first; one that does not has no region
        services.TryAddSingleton(new OperatingSystemRegion(null));
        services.AddSingleton<IDefaultCurrencyService, DefaultCurrencyService>();
        services.AddSingleton<HeartbeatService>();
        services.AddSingleton<IHeartbeatService>(sp => sp.GetRequiredService<HeartbeatService>());
        services.AddHostedService(sp => sp.GetRequiredService<HeartbeatService>());

        services.AddSingleton<IConnectionReachabilityProbe, DbContextReachabilityProbe>();
        services.AddSingleton<ConnectionHealthMonitor>();
        services.AddSingleton<IConnectionHealthMonitor>(sp => sp.GetRequiredService<ConnectionHealthMonitor>());

        services.AddSingleton<ICompanionIntakeService, CompanionIntakeService>();
        services.AddSingleton<ICompanionQueueStatusService, CompanionQueueStatusService>();
        services.AddSingleton<ICompanionBrowseService, CompanionBrowseService>();

        services.AddSingleton<ILibraryMigrationService, LibraryMigrationService>();
        services.AddSingleton<ICsvArchiveRestoreService, CsvArchiveRestoreService>();
        return services;
    }
}
