using System;
using System.Linq;
using System.Threading.Tasks;
using BookDB.Data.Sqlite;
using BookDB.TestSupport;
using DbUp.Engine;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.Data.Tests;

/// <summary>
/// The upgrade turns a book's Lexile level into text: a number from before keeps its digits, and the book's search
/// index still follows the book, as the column is replaced under the triggers.
/// </summary>
public sealed class SqliteLexileLevelMigrationTests : IDisposable
{
    private readonly string _databasePath = TestTemp.NewPath(".db");
    private readonly string _copyFolder = TestTemp.NewPath(".upgrade-copies");

    public void Dispose()
    {
        SqliteTestDatabase.Delete(_databasePath);
        if (System.IO.Directory.Exists(_copyFolder))
            foreach (var copy in System.IO.Directory.GetFiles(_copyFolder))
                SqliteTestDatabase.Delete(copy);
    }

    private static SqlScript[] ShippedScripts(string? except) =>
        typeof(SqliteDbUpRunner).Assembly.GetManifestResourceNames()
            .Where(name => name.EndsWith(".sql", StringComparison.Ordinal) && (except is null || !name.Contains(except, StringComparison.Ordinal)))
            .Order(StringComparer.Ordinal)
            .Select(name => SqlScript.FromStream(name, typeof(SqliteDbUpRunner).Assembly.GetManifestResourceStream(name)!))
            .ToArray();

    private Task RunAsync(string connectionString, SqlScript[] scripts) =>
        new SqliteDbUpRunner(connectionString, NullLogger<DatabaseStartupService>.Instance, _copyFolder, scripts)
            .RunAsync(new Progress<(int applied, int total)>(), TestContext.Current.CancellationToken);

    private static string? Scalar(string connectionString, string sql)
    {
        using var connection = new SqliteConnection($"{connectionString};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar()?.ToString();
    }

    [Fact]
    public async Task TheUpgrade_KeepsALexileNumberAsItsDigits_AndTheSearchIndexFollowsTheBook()
    {
        var connectionString = $"Data Source={_databasePath}";
        await RunAsync(connectionString, ShippedScripts(except: "V011_LexileLevelAsText"));
        Scalar(connectionString,
            "INSERT INTO Book (BookId, Title, LexileLevel) VALUES (1, 'Eragon', 890), (2, 'Rama', NULL);");

        await RunAsync(connectionString, ShippedScripts(except: null));

        Assert.Equal("text", Scalar(connectionString, "SELECT typeof(LexileLevel) FROM Book WHERE BookId = 1"));
        Assert.Equal("890", Scalar(connectionString, "SELECT LexileLevel FROM Book WHERE BookId = 1"));
        Assert.Equal("null", Scalar(connectionString, "SELECT typeof(LexileLevel) FROM Book WHERE BookId = 2"));
        Assert.Equal("Eragon", Scalar(connectionString, "SELECT Title FROM Book WHERE BookId = 1"));

        Scalar(connectionString, "UPDATE Book SET Title = 'Eldest', LexileLevel = 'AD590L' WHERE BookId = 1");
        Assert.Equal("1", Scalar(connectionString, "SELECT rowid FROM fts_books WHERE fts_books MATCH 'eldest'"));
        Assert.Null(Scalar(connectionString, "SELECT rowid FROM fts_books WHERE fts_books MATCH 'eragon'"));
        Assert.Equal("AD590L", Scalar(connectionString, "SELECT LexileLevel FROM Book WHERE BookId = 1"));
    }
}
