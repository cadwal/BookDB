using System;
using System.Threading;
using System.Threading.Tasks;
using DotNet.Testcontainers.Containers;
using MySqlConnector;
using Testcontainers.MariaDb;
using Testcontainers.MySql;
using Xunit;

[assembly: AssemblyFixture(typeof(BookDB.Data.MySql.Tests.MySqlSharedServer))]
[assembly: AssemblyFixture(typeof(BookDB.Data.MySql.Tests.MariaDbSharedServer))]

namespace BookDB.Data.MySql.Tests;

/// <summary>
/// One disposable database container per engine for the whole test assembly, started when the first class asks for a
/// database. The provider must work on both engines that speak the MySQL protocol, so the suite runs against two
/// pinned images via the concrete servers below. When no Docker daemon is reachable (e.g. the WSL Docker Engine is
/// not running), startup fails gracefully and <see cref="IsAvailable"/> stays false so tests skip rather than fail.
/// </summary>
public abstract class MySqlEngineServer : IAsyncDisposable
{
    private readonly Lazy<Task> _started;
    private IContainer? _container;
    private string _connectionString = string.Empty;

    protected MySqlEngineServer() => _started = new Lazy<Task>(StartAsync);

    public bool IsAvailable { get; private set; }

    public string SkipReason { get; private set; } = string.Empty;

    /// <summary>Engine label for skip messages (e.g. "MySQL", "MariaDB").</summary>
    protected abstract string EngineName { get; }

    /// <summary>Builds the engine-specific container. Build() resolves the Docker endpoint eagerly, so it runs
    /// inside the availability guard.</summary>
    protected abstract IContainer BuildContainer();

    private async Task StartAsync()
    {
        SkipReason = $"Docker is not available; skipping {EngineName} tests.";
        try
        {
            _container = BuildContainer();
            await _container.StartAsync();
            _connectionString = ((IDatabaseContainer)_container).GetConnectionString();
            IsAvailable = true;
        }
        catch (Exception ex)
        {
            // No reachable Docker daemon — record the reason and let tests skip cleanly. Use the exception type,
            // not its message: the Testcontainers message is multi-line and repeats per skipped test, flooding
            // the CI log with identical socket errors on runners that have no Docker.
            IsAvailable = false;
            SkipReason = $"Docker is not available; skipping {EngineName} tests ({ex.GetType().Name}).";
        }
    }

    /// <summary>Creates an empty database on the shared server for one test class, and returns the connection string
    /// of the container's own account on it, or null when no Docker daemon is reachable.</summary>
    public async Task<string?> CreateDatabaseAsync(CancellationToken cancellationToken)
    {
        await _started.Value;
        if (!IsAvailable)
            return null;

        var name = "bookdb_" + Guid.NewGuid().ToString("N");
        var user = new MySqlConnectionStringBuilder(_connectionString).UserID;
        // The container's own account may not create databases; its root account has the same password.
        var rootConnectionString = new MySqlConnectionStringBuilder(_connectionString) { UserID = "root" }.ConnectionString;
        await using (var admin = new MySqlConnection(rootConnectionString))
        {
            await admin.OpenAsync(cancellationToken);
            await using var create = new MySqlCommand(
                $"CREATE DATABASE `{name}`; GRANT ALL ON `{name}`.* TO '{user}'@'%'", admin);
            await create.ExecuteNonQueryAsync(cancellationToken);
        }

        return new MySqlConnectionStringBuilder(_connectionString) { Database = name }.ConnectionString;
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
            await _container.DisposeAsync();
    }
}

// Both servers keep the data directory in memory: durability is not under test, and each test migrates a database of its own, which
// on a disk-backed volume (the WSL engine's) is the whole cost of the suite. The connection limit is raised because
// every test class of the assembly connects to the one server at once.
public sealed class MySqlSharedServer : MySqlEngineServer
{
    protected override string EngineName => "MySQL";
    protected override IContainer BuildContainer() =>
        new MySqlBuilder("mysql:8.0").WithTmpfsMount("/var/lib/mysql").WithCommand("--max-connections=1000").Build();
}

public sealed class MariaDbSharedServer : MySqlEngineServer
{
    protected override string EngineName => "MariaDB";
    protected override IContainer BuildContainer() =>
        new MariaDbBuilder("mariadb:11").WithTmpfsMount("/var/lib/mysql").WithCommand("--max-connections=1000").Build();
}

