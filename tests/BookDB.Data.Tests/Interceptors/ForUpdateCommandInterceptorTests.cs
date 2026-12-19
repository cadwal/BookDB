using BookDB.Data.Sqlite;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Data.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace BookDB.Data.Tests.Interceptors;

/// <summary>
/// The command a read marked with <see cref="ForUpdateQueryExtensions.ForUpdate{T}"/> sends ends in <c>FOR UPDATE</c>,
/// wherever the mark sits among the query's tags, and no other read's does. The commands are recorded, not run: SQLite
/// has no <c>FOR UPDATE</c>.
/// </summary>
public sealed class ForUpdateCommandInterceptorTests
{
    private readonly CommandRecorder _recorder = new();

    private BookDbContext Context() => new(new DbContextOptionsBuilder<BookDbContext>()
        .UseBookDbSqlite("Data Source=:memory:")
        .AddInterceptors(new ForUpdateCommandInterceptor(), _recorder)
        .Options);

    [Fact]
    public async Task AMarkedRead_IsLocked()
    {
        await using var context = Context();

        await context.Books.Where(book => book.BookId == 1).Select(book => book.BookId).ForUpdate()
            .FirstOrDefaultAsync(TestContext.Current.CancellationToken);

        Assert.EndsWith(" FOR UPDATE", _recorder.CommandText);
    }

    [Fact]
    public async Task AMarkedRead_IsLocked_AfterAnotherTag()
    {
        await using var context = Context();

        await context.Books.TagWith("Another tag").Where(book => book.BookId == 1).Select(book => book.BookId).ForUpdate()
            .FirstOrDefaultAsync(TestContext.Current.CancellationToken);

        Assert.EndsWith(" FOR UPDATE", _recorder.CommandText);
    }

    [Fact]
    public void AMarkedRead_IsLocked_WhenReadSynchronously()
    {
        using var context = Context();

        context.Books.Where(book => book.BookId == 1).Select(book => book.BookId).ForUpdate().FirstOrDefault();

        Assert.EndsWith(" FOR UPDATE", _recorder.CommandText);
    }

    [Fact]
    public async Task AnUnmarkedRead_IsNotLocked()
    {
        await using var context = Context();

        await context.Books.TagWith("Another tag").Where(book => book.BookId == 1).Select(book => book.BookId)
            .FirstOrDefaultAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain("FOR UPDATE", _recorder.CommandText);
    }

    /// <summary>Keeps the text of the last command, and answers it with no rows instead of running it.</summary>
    private sealed class CommandRecorder : DbCommandInterceptor
    {
        public string? CommandText { get; private set; }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result) =>
            Record(command);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(Record(command));

        private InterceptionResult<DbDataReader> Record(DbCommand command)
        {
            CommandText = command.CommandText;
            return InterceptionResult<DbDataReader>.SuppressWithResult(new DataTable().CreateDataReader());
        }
    }
}
