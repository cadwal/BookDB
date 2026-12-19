using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.Interfaces;
using BookDB.Data.MySql;
using BookDB.Data.PostgreSQL;
using BookDB.Data.Sqlite;
using BookDB.Desktop.Startup;
using BookDB.Logic.Books;
using BookDB.Models.Configuration;
using BookDB.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Xunit;

namespace BookDB.Desktop.Tests.Startup;

/// <summary>
/// The bootstrap over a folder of its own. <see cref="AppHost.Build"/> sets the process's cultures and its
/// static logger, so each test puts both back; the assembly runs serially, so nothing sees them meanwhile.
/// </summary>
public sealed class AppHostBuildTests : IDisposable
{
    // Nothing listens on port 1, and a refused connection is immediate: a build that tried to connect would
    // fail here rather than pass by finding a server.
    private const string UnreachableHost = "127.0.0.1";
    private const int UnreachablePort = 1;

    private readonly AppDataLocation _location =
        new(Path.Combine(TestTemp.Root, $"bookdb_host_{Guid.NewGuid():N}"), IsOverride: true);

    private readonly ILogger _logger = Log.Logger;
    private readonly CultureInfo _culture = Thread.CurrentThread.CurrentCulture;
    private readonly CultureInfo _uiCulture = Thread.CurrentThread.CurrentUICulture;
    private readonly CultureInfo? _defaultCulture = CultureInfo.DefaultThreadCurrentCulture;
    private readonly CultureInfo? _defaultUiCulture = CultureInfo.DefaultThreadCurrentUICulture;

    public void Dispose()
    {
        Log.CloseAndFlush();
        Log.Logger = _logger;

        Thread.CurrentThread.CurrentCulture = _culture;
        Thread.CurrentThread.CurrentUICulture = _uiCulture;
        CultureInfo.DefaultThreadCurrentCulture = _defaultCulture;
        CultureInfo.DefaultThreadCurrentUICulture = _defaultUiCulture;

        try { Directory.Delete(_location.FolderPath, recursive: true); }
        catch (IOException) { /* the run's temp root is swept as a whole */ }
    }

    [Fact]
    public async Task AFirstRunCreatesTheFolderAndItsConfig_AndBuildsTheSqliteBranch()
    {
        Assert.False(Directory.Exists(_location.FolderPath));

        var host = AppHost.Build(_location);
        await using (host)
        {
            Assert.True(File.Exists(_location.ConfigPath));
            Assert.Equal(nameof(DatabaseBackend.Sqlite), BootstrapConfig.Load(_location.ConfigPath)!.Backend);

            var settings = host.Services.GetRequiredService<AppSettings>();
            Assert.Equal(DatabaseBackend.Sqlite, settings.Backend);
            Assert.Equal(_location.ConfigPath, settings.ConfigPath);
            Assert.Equal(_location.LibraryPath, settings.SqliteLibraryPath);
            Assert.False(host.RequiresStartupConnectivityCheck);

            Assert.Same(_location, host.Services.GetRequiredService<AppDataLocation>());
            Assert.IsType<SqliteDbUpRunner>(host.Services.GetRequiredService<IDbUpRunner>());
            Assert.IsType<SqliteBackupStrategy>(host.Services.GetRequiredService<IBackupStrategy>());
            Assert.IsType<SqliteConnectionFailureClassifier>(host.Services.GetRequiredService<IConnectionFailureClassifier>());
        }

        Assert.False(File.Exists(_location.LibraryPath));
    }

    [Fact]
    public async Task ThePostgresBranchBuildsAgainstAnUnreachableServer()
    {
        WriteConfig(new BootstrapConfig
        {
            Backend = nameof(DatabaseBackend.PostgreSql),
            Postgres = { Host = UnreachableHost, Port = UnreachablePort, Username = "bookdb" },
        });

        await using var host = AppHost.Build(_location);

        AssertRemote(host, DatabaseBackend.PostgreSql);
        Assert.IsType<PostgresDbUpRunner>(host.Services.GetRequiredService<IDbUpRunner>());
        Assert.IsType<PostgresBackupStrategy>(host.Services.GetRequiredService<IBackupStrategy>());
        Assert.IsType<PostgresConnectionFailureClassifier>(host.Services.GetRequiredService<IConnectionFailureClassifier>());
    }

    [Fact]
    public async Task TheMySqlBranchBuildsAgainstAnUnreachableServer()
    {
        WriteConfig(new BootstrapConfig
        {
            Backend = nameof(DatabaseBackend.MySql),
            MySql = { Host = UnreachableHost, Port = UnreachablePort, Username = "bookdb" },
        });

        await using var host = AppHost.Build(_location);

        AssertRemote(host, DatabaseBackend.MySql);
        Assert.IsType<MySqlDbUpRunner>(host.Services.GetRequiredService<IDbUpRunner>());
        Assert.IsType<MySqlBackupStrategy>(host.Services.GetRequiredService<IBackupStrategy>());
        Assert.IsType<MySqlConnectionFailureClassifier>(host.Services.GetRequiredService<IConnectionFailureClassifier>());
    }

    [Fact]
    public async Task TheOperatingSystemsRegionSurvivesTheUiLanguage_SoTheDefaultCurrencyIsTheUsersOwn()
    {
        WriteConfig(new BootstrapConfig { Language = "en" });
        Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

        await using var host = AppHost.Build(_location);

        Assert.Equal("en", CultureInfo.CurrentCulture.Name);
        var region = host.Services.GetRequiredService<OperatingSystemRegion>();
        Assert.Equal("en-AU", region.CultureName);
        Assert.Equal("AUD", CurrencyCatalogue.CodeForCulture(region.CultureName));
        Assert.IsType<DefaultCurrencyService>(host.Services.GetRequiredService<IDefaultCurrencyService>());
    }

    private void WriteConfig(BootstrapConfig config)
    {
        Directory.CreateDirectory(_location.FolderPath);
        config.Save(_location.ConfigPath);
    }

    private void AssertRemote(AppHost host, DatabaseBackend backend)
    {
        var settings = host.Services.GetRequiredService<AppSettings>();
        Assert.Equal(backend, settings.Backend);
        Assert.Equal(_location.ConfigPath, settings.ConfigPath);
        Assert.Null(settings.SqliteLibraryPath);
        Assert.Contains(UnreachableHost, settings.ConnectionString, StringComparison.Ordinal);
        Assert.True(host.RequiresStartupConnectivityCheck);
        Assert.False(File.Exists(_location.LibraryPath));
    }
}
