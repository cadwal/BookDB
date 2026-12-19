using System.Threading.Tasks;
using BookDB.Data.Interfaces;
using BookDB.Models.Configuration;
using Npgsql;
using Xunit;

namespace BookDB.Data.PostgreSQL.Tests;

public sealed class PostgresConnectionProberContainerTests : IClassFixture<PostgresTestDbFixture>
{
    private readonly PostgresTestDbFixture _fixture;

    public PostgresConnectionProberContainerTests(PostgresTestDbFixture fixture) => _fixture = fixture;

    private (PostgresOptions options, string? password) OptionsFromFixture()
    {
        var builder = new NpgsqlConnectionStringBuilder(_fixture.ConnectionString);
        var options = new PostgresOptions
        {
            Host = builder.Host!,
            Port = builder.Port,
            Database = builder.Database!,
            Username = builder.Username!,
            SslMode = "Disable", // the test container does not serve TLS
        };
        return (options, builder.Password);
    }

    [Fact]
    public async Task ProbeAsync_AgainstContainer_Succeeds_WithVersionAndNoBookCount()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var (options, password) = OptionsFromFixture();

        var result = await new PostgresConnectionProber()
            .ProbeAsync(options, password, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(result.ServerVersion));
        Assert.Null(result.BookCount); // bare container has no BookDB schema yet
    }

    [Fact]
    public async Task ProbeAsync_WithWrongPassword_ReturnsAuthenticationFailed()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var (options, password) = OptionsFromFixture();

        var result = await new PostgresConnectionProber()
            .ProbeAsync(options, password + "-wrong", TestContext.Current.CancellationToken);

        Assert.Equal(ConnectionProbeStatus.AuthenticationFailed, result.Status);
    }
}
