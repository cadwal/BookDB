using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Data.Sqlite;
using BookDB.Models.Entities;
using BookDB.TestSupport;
using DbUp.Engine;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.Data.Tests;

/// <summary>
/// SQLite stores every date in one form, yyyy-MM-ddTHH:mm:ss.ffffffZ: written so by the converter, and
/// rewritten so by V004 from what EF and the column defaults wrote before.
/// </summary>
public sealed class SqliteDateFormTests : IDisposable
{
    private const string StoredForm =
        "[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]T[0-9][0-9]:[0-9][0-9]:[0-9][0-9].[0-9][0-9][0-9][0-9][0-9][0-9]Z";

    private readonly List<string> _databasePaths = [];
    private readonly string _copyFolder = TestTemp.NewPath(".upgrade-copies");

    public void Dispose()
    {
        foreach (var path in _databasePaths)
            SqliteTestDatabase.Delete(path);
        if (Directory.Exists(_copyFolder))
            foreach (var copy in Directory.GetFiles(_copyFolder))
                SqliteTestDatabase.Delete(copy);
    }

    private string NewConnectionString()
    {
        var path = TestTemp.NewPath(".db");
        _databasePaths.Add(path);
        return $"Data Source={path}";
    }

    private static IReadOnlyList<SqlScript> ShippedScripts(Func<string, bool> include)
    {
        var assembly = typeof(SqliteDbUpRunner).Assembly;
        return assembly.GetManifestResourceNames()
            .Where(name => name.EndsWith(".sql", StringComparison.Ordinal) && include(name))
            .Order(StringComparer.Ordinal)
            .Select(name => SqlScript.FromStream(name, assembly.GetManifestResourceStream(name)!))
            .ToList();
    }

    private Task RunAsync(string connectionString, IReadOnlyList<SqlScript>? scripts = null) =>
        new SqliteDbUpRunner(connectionString, NullLogger<DatabaseStartupService>.Instance, _copyFolder, scripts ?? ShippedScripts(_ => true))
        .RunAsync(new Progress<(int applied, int total)>(), TestContext.Current.CancellationToken);

    private static List<string?> Column(string connectionString, string sql)
    {
        using var connection = new SqliteConnection($"{connectionString};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var values = new List<string?>();
        while (reader.Read())
            values.Add(reader.IsDBNull(0) ? null : reader.GetString(0));
        return values;
    }

    private static void Execute(string connectionString, string sql)
    {
        using var connection = new SqliteConnection($"{connectionString};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    // Every DATETIME column of the library's own tables, read from the schema so a new one is covered.
    private static List<(string Table, string Column)> DateColumns(string connectionString)
    {
        using var connection = new SqliteConnection($"{connectionString};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT m.name, p.name FROM sqlite_master m JOIN pragma_table_info(m.name) p " +
            "WHERE m.type = 'table' AND p.type = 'DATETIME' AND m.name <> 'SchemaVersions'";
        using var reader = command.ExecuteReader();
        var columns = new List<(string, string)>();
        while (reader.Read())
            columns.Add((reader.GetString(0), reader.GetString(1)));
        return columns;
    }

    [Fact]
    public async Task EveryDateSaved_IsStoredInTheOneForm_AndReadsBackAsTheSameUtcInstant()
    {
        var connectionString = NewConnectionString();
        await RunAsync(connectionString);
        var options = new DbContextOptionsBuilder<BookDbContext>().UseBookDbSqlite(connectionString).Options;
        var added = new DateTime(2026, 10, 14, 9, 30, 15, DateTimeKind.Utc).AddTicks(1234567);
        var wholeDay = new DateTime(2017, 3, 25, 0, 0, 0, DateTimeKind.Utc);

        await using (var database = new BookDbContext(options))
        {
            var book = new Book
            {
                Title = "Dates",
                Added = added,
                Updated = added,
                PurchaseDate = wholeDay,
                DateLastRead = wholeDay,
                ValuationDate = wholeDay,
            };
            database.Books.Add(book);
            await database.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var stored = DateColumns(connectionString)
            .SelectMany(column => Column(connectionString, $"SELECT {column.Column} FROM {column.Table}"))
            .Where(value => value is not null)
            .ToList();
        Assert.Equal(5, stored.Count);
        Assert.All(stored, value => Assert.Matches(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{6}Z$", value));

        await using (var database = new BookDbContext(options))
        {
            var book = await database.Books.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Equal(DateTimeKind.Utc, book.Added.Kind);
            Assert.Equal(added.AddTicks(-(added.Ticks % 10)), book.Added);
            Assert.Equal(wholeDay, book.PurchaseDate);
        }
    }

    [Fact]
    public async Task TheRewrite_TurnsEveryEarlierFormIntoTheOneForm()
    {
        var connectionString = NewConnectionString();
        await RunAsync(connectionString, ShippedScripts(name => !name.Contains("V004_", StringComparison.Ordinal)));
        Execute(connectionString,
            "INSERT INTO Book (BookId, Title, Added, Updated, PurchaseDate, DateLastRead, ValuationDate) VALUES " +
            "(1, 'No fraction', '2017-03-25 00:00:00', '2026-06-26 19:40:53', NULL, NULL, '2017-03-25 00:00:00')," +
            "(2, 'Seven digits', '2026-07-15 13:52:03.5583458', '2026-07-15 13:52:03.5583923', NULL, NULL, NULL)," +
            "(3, 'Trimmed fraction', '2026-07-22 13:07:40.30217', '2026-08-05 21:09:33.373907', NULL, NULL, NULL)," +
            "(4, 'Column default', '2026-10-14T09:30:15Z', '2026-10-14T09:30:15Z', NULL, NULL, NULL)," +
            "(5, 'Unknown shape', 'last spring', '2026-10-14 09:30:15', NULL, NULL, NULL)");

        await RunAsync(connectionString);

        Assert.Equal(
            [
                "2017-03-25T00:00:00.000000Z", "2026-07-15T13:52:03.558345Z", "2026-07-22T13:07:40.302170Z",
                "2026-10-14T09:30:15.000000Z", "last spring",
            ],
            Column(connectionString, "SELECT Added FROM Book ORDER BY BookId"));
        Assert.Equal(
            [
                "2026-06-26T19:40:53.000000Z", "2026-07-15T13:52:03.558392Z", "2026-08-05T21:09:33.373907Z",
                "2026-10-14T09:30:15.000000Z", "2026-10-14T09:30:15.000000Z",
            ],
            Column(connectionString, "SELECT Updated FROM Book ORDER BY BookId"));
        Assert.Equal(
            ["2017-03-25T00:00:00.000000Z", null, null, null, null],
            Column(connectionString, "SELECT ValuationDate FROM Book ORDER BY BookId"));
    }

    [Fact]
    public async Task TheRewrite_CoversEveryDateColumnOfTheSchema()
    {
        // The schema V004 ran against: a date column added after it has only ever been written by the converter.
        var connectionString = NewConnectionString();
        await RunAsync(connectionString, ShippedScripts(name =>
            int.Parse(Regex.Match(name, @"\.V(\d{3})_").Groups[1].Value, CultureInfo.InvariantCulture) < 4));
        var rewritten = ShippedScripts(name => name.Contains("V004_", StringComparison.Ordinal)).Single().Contents;

        Assert.All(DateColumns(connectionString), column =>
            Assert.Contains($"UPDATE {column.Table} SET {column.Column} =", rewritten, StringComparison.Ordinal));
    }

    [Fact]
    public void TheScriptsPattern_IsTheConvertersFormat()
    {
        var stored = SqliteModelCustomizer.ToStored(new DateTime(2026, 10, 14, 9, 30, 15, DateTimeKind.Utc));

        Assert.True(Column("Data Source=:memory:", $"SELECT '{stored}' GLOB '{StoredForm}'").Single() == "1");
    }
}
