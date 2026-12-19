using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace BookDB.Data.MySql.Tests;

/// <summary>
/// A test class's database on the assembly's shared server for its engine: empty, and its own, so classes do not
/// see one another's tables. Tests that need further databases create them on the same server.
/// </summary>
public abstract class MySqlTestDbFixture : IAsyncLifetime
{
    private readonly MySqlEngineServer _server;

    protected MySqlTestDbFixture(MySqlEngineServer server) => _server = server;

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

public sealed class MySqlServerFixture : MySqlTestDbFixture
{
    public MySqlServerFixture(MySqlSharedServer server) : base(server) { }
}

public sealed class MariaDbFixture : MySqlTestDbFixture
{
    public MariaDbFixture(MariaDbSharedServer server) : base(server) { }
}
