using System;
using System.IO;
using System.Threading.Tasks;
using BookDB.Desktop.Library;
using BookDB.Models.Configuration;
using Xunit;
using BookDB.TestSupport;

namespace BookDB.Desktop.Tests.Library;

public sealed class MigrationTargetBuilderTests
{
    // A SQLite target's backup strategy and maintenance provider depend on AppSettings, so the isolated
    // target container must register one — otherwise building the target throws while resolving IBackupStrategy
    // and "Move library → SQLite" fails before any copy.
    [Fact]
    public async Task BuildAsync_SqliteTarget_BuildsWithoutMissingAppSettings()
    {
        var path = Path.Combine(TestTemp.Root, $"bookdb_migtarget_{Guid.NewGuid():N}.db");
        try
        {
            var builder = new MigrationTargetBuilder();

            await using var target = await builder.BuildAsync(
                DatabaseBackend.Sqlite, $"Data Source={path}", TestContext.Current.CancellationToken);

            Assert.NotNull(target.Factory);
            Assert.NotNull(target.Resync);
            Assert.NotNull(target.Backup);
        }
        finally
        {
            SqliteTestDatabase.Delete(path);
        }
    }
}
