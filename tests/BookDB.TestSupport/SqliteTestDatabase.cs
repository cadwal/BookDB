using System;
using System.IO;
using Microsoft.Data.Sqlite;

namespace BookDB.TestSupport;

/// <summary>
/// The end of a test's file-backed SQLite database.
/// <para>
/// Disposing a connection does not close the file: Microsoft.Data.Sqlite pools it, and the pooled handle
/// holds the database, its <c>-wal</c> and its <c>-shm</c> open until the process exits. A test that only
/// deletes the file therefore deletes nothing on Windows, and every run left a few hundred files that
/// <see cref="TestTemp"/> could not remove. <c>GC.Collect</c> did not help: a pooled connection is still
/// referenced, so there is nothing for the collector to finalize.
/// </para>
/// </summary>
internal static class SqliteTestDatabase
{
    /// <summary>
    /// Closes the pooled connections to <paramref name="databasePath"/> and deletes the database with its
    /// <c>-wal</c> and <c>-shm</c>. The test that created the database owns it, so its <c>Dispose</c> calls this.
    /// </summary>
    /// <param name="databasePath">The path the test's connection string named as <c>Data Source={path}</c>,
    /// which is the key of the pool to clear.</param>
    internal static void Delete(string databasePath)
    {
        // This database's pool only: ClearAllPools() is process-wide and disposes the native handle of
        // connections other test classes are using in parallel.
        using (var poolKey = new SqliteConnection($"Data Source={databasePath}"))
            SqliteConnection.ClearPool(poolKey);

        foreach (var path in new[] { databasePath, databasePath + "-wal", databasePath + "-shm" })
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A connection the test never disposed still holds the file. TestTemp names it at exit.
            }
        }
    }
}
