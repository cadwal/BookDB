using System.Threading.Tasks;
using BookDB.Data.Interfaces;
using BookDB.Models.Configuration;
using MySqlConnector;
using Xunit;

namespace BookDB.Data.MySql.Tests;

/// <summary>
/// Probes a live container: a clean probe returns the version with no book count (bare server, no BookDB schema),
/// and a wrong password is classified as an authentication failure. Run on both engines via the subclasses.
/// </summary>
public abstract class MySqlConnectionProberContainerTests
{
    private readonly MySqlTestDbFixture _fixture;

    protected MySqlConnectionProberContainerTests(MySqlTestDbFixture fixture) => _fixture = fixture;

    private (MySqlOptions options, string? password) OptionsFromFixture()
    {
        var builder = new MySqlConnectionStringBuilder(_fixture.ConnectionString);
        var options = new MySqlOptions
        {
            Host = builder.Server,
            Port = (int)builder.Port,
            Database = builder.Database,
            Username = builder.UserID,
            SslMode = builder.SslMode.ToString(),
        };
        return (options, builder.Password);
    }

    [Fact]
    public async Task ProbeAsync_AgainstContainer_Succeeds_WithVersionAndNoBookCount()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var (options, password) = OptionsFromFixture();

        var result = await new MySqlConnectionProber()
            .ProbeAsync(options, password, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.ErrorDetail);
        Assert.False(string.IsNullOrWhiteSpace(result.ServerVersion));
        Assert.Null(result.BookCount); // bare container has no BookDB schema yet
    }

    [Fact]
    public async Task ProbeAsync_WithWrongPassword_ReturnsAuthenticationFailed()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var (options, password) = OptionsFromFixture();

        var result = await new MySqlConnectionProber()
            .ProbeAsync(options, password + "-wrong", TestContext.Current.CancellationToken);

        Assert.Equal(ConnectionProbeStatus.AuthenticationFailed, result.Status);
    }
}

public sealed class MySqlServerConnectionProberTests : MySqlConnectionProberContainerTests, IClassFixture<MySqlServerFixture>
{
    public MySqlServerConnectionProberTests(MySqlServerFixture fixture) : base(fixture) { }
}

public sealed class MariaDbConnectionProberTests : MySqlConnectionProberContainerTests, IClassFixture<MariaDbFixture>
{
    public MariaDbConnectionProberTests(MariaDbFixture fixture) : base(fixture) { }
}
