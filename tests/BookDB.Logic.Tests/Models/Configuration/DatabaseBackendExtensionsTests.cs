using BookDB.Models.Configuration;
using Xunit;

namespace BookDB.Logic.Tests.Models.Configuration;

public sealed class DatabaseBackendExtensionsTests
{
    [Theory]
    [InlineData(DatabaseBackend.Sqlite, false)]
    [InlineData(DatabaseBackend.PostgreSql, true)]
    [InlineData(DatabaseBackend.MySql, true)]
    public void IsRemote_classifies_backends(DatabaseBackend backend, bool expected)
    {
        Assert.Equal(expected, backend.IsRemote());
    }
}
