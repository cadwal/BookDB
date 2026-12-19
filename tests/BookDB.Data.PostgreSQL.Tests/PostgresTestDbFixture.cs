using System;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

[assembly: AssemblyFixture(typeof(BookDB.Data.PostgreSQL.Tests.PostgresSharedServer))]

namespace BookDB.Data.PostgreSQL.Tests;

/// <summary>
/// One disposable PostgreSQL container (pinned <c>postgres:16-alpine</c>) for the whole test assembly, started when
/// the first class asks for a database. When no Docker daemon is reachable (e.g. the WSL Docker Engine is not
/// running), startup fails gracefully and <see cref="IsAvailable"/> stays false so tests skip rather than fail.
/// </summary>
public sealed class PostgresSharedServer : IAsyncDisposable
{
    private readonly Lazy<Task> _started;
    private PostgreSqlContainer? _container;
    private string _connectionString = string.Empty;

    public PostgresSharedServer() => _started = new Lazy<Task>(StartAsync);

    public bool IsAvailable { get; private set; }

    public string SkipReason { get; private set; } = "Docker is not available; skipping PostgreSQL tests.";

    private async Task StartAsync()
    {
        try
        {
            // Build() resolves the Docker endpoint eagerly, so it must be inside the guard too — it throws
            // DockerUnavailableException when no daemon is reachable. The connection limit is raised because
            // every test class of the assembly connects to the one server at once.
            _container = new PostgreSqlBuilder("postgres:16-alpine").WithCommand("-c", "max_connections=1000").Build();
            await _container.StartAsync();
            _connectionString = _container.GetConnectionString();
            IsAvailable = true;
        }
        catch (Exception ex)
        {
            // No reachable Docker daemon — record the reason and let tests skip cleanly. Use the exception
            // type, not its message: the Testcontainers message is multi-line and repeats per skipped test,
            // flooding the CI log with identical socket errors on runners that have no Docker (Windows/macOS).
            IsAvailable = false;
            SkipReason = $"Docker is not available; skipping PostgreSQL tests ({ex.GetType().Name}).";
        }
    }

    /// <summary>Creates an empty database on the shared server for one test class, and returns its connection
    /// string, or null when no Docker daemon is reachable.</summary>
    public async Task<string?> CreateDatabaseAsync(CancellationToken cancellationToken)
    {
        await _started.Value;
        if (!IsAvailable)
            return null;

        var name = "bookdb_" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(_connectionString))
        {
            await admin.OpenAsync(cancellationToken);
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", admin);
            await create.ExecuteNonQueryAsync(cancellationToken);
        }

        return new NpgsqlConnectionStringBuilder(_connectionString) { Database = name }.ConnectionString;
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
            await _container.DisposeAsync();
    }
}

/// <summary>A test class's database on the assembly's shared server: empty, and its own, so classes do not see one
/// another's tables.</summary>
public sealed class PostgresTestDbFixture : IAsyncLifetime
{
    private readonly PostgresSharedServer _server;

    public PostgresTestDbFixture(PostgresSharedServer server) => _server = server;

    public bool IsAvailable { get; private set; }

    public string SkipReason => _server.SkipReason;

    public string ConnectionString { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        var connectionString = await _server.CreateDatabaseAsync(CancellationToken.None);
        IsAvailable = connectionString is not null;
        ConnectionString = connectionString ?? string.Empty;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
