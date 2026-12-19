using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Xunit;

namespace BookDB.Data.Tests;

public sealed class SeedTests(SqliteTestDbFixture fixture) : IClassFixture<SqliteTestDbFixture>
{
    private readonly SqliteTestDbFixture _fixture = fixture;

    [Fact]
    public async Task AllLookupTablesSeeded()
    {
        var lookupTables = new[]
        {
            "Category", "Condition", "ContributorRole", "Edition", "Format",
            "Language", "Location", "Owner", "Publisher", "PurchasePlace",
            "Rating", "ReadingLevel", "Series", "Source", "Status"
        };

        await using var conn = new SqliteConnection(_fixture.ConnectionString);
        await conn.OpenAsync(TestContext.Current.CancellationToken);

        foreach (var table in lookupTables)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT COUNT(*) FROM \"{table}\"";
            var count = (long)(await cmd.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
            Assert.True(count > 0, $"Expected seed data in {table}, but found 0 rows");
        }
    }

    [Fact]
    public async Task DefaultCollectionsExist()
    {
        await using var conn = new SqliteConnection(_fixture.ConnectionString);
        await conn.OpenAsync(TestContext.Current.CancellationToken);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Collection";
        var count = (long)(await cmd.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;

        Assert.True(count > 0, "Expected at least one default Collection, but found 0 rows");
    }

    [Fact]
    public async Task ContributorRolesSeededWithStandardAndComicRoles()
    {
        var requiredCodes = new[]
        {
            "Author", "Editor", "Translator", "Illustrator",
            "Writer", "Penciller", "Inker", "Colorist", "Letterer", "CoverArtist"
        };

        await using var conn = new SqliteConnection(_fixture.ConnectionString);
        await conn.OpenAsync(TestContext.Current.CancellationToken);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Code FROM ContributorRole";

        var foundCodes = new System.Collections.Generic.List<string>();
        await using var reader = await cmd.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            foundCodes.Add(reader.GetString(0));
        }

        foreach (var code in requiredCodes)
        {
            Assert.Contains(code, foundCodes);
        }
    }
}
