using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Data.Interfaces;
using BookDB.Data.Sqlite;
using BookDB.Models.Entities;
using BookDB.Models.Enums;
using BookDB.Models.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BookDB.Data.Tests;

/// <summary>
/// The SQLite search provider's operator matrix, run against a migrated database: every text and relation
/// operator is executed and its result checked, so a predicate SQLite cannot translate fails here, as does one
/// that matches the wrong books. Text predicates are case-sensitive (binary collation); relation equality folds
/// case through <c>NOCASE</c>. The PostgreSQL and MySQL providers carry the same matrix in their container tests.
/// </summary>
public sealed class SqliteBookSearchProviderTests(SqliteTestDbFixture fixture) : IClassFixture<SqliteTestDbFixture>
{
    private readonly SqliteTestDbFixture _fixture = fixture;

    public static TheoryData<SearchField> RelationFields =>
    [
        SearchField.Author, SearchField.Publisher, SearchField.Series, SearchField.Category, SearchField.Format,
        SearchField.Language, SearchField.Rating, SearchField.Status, SearchField.Location, SearchField.Owner,
    ];

    private ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IDataChangeTracker, DataChangeTracker>();
        services.AddSqliteProvider(_fixture.ConnectionString);
        return services.BuildServiceProvider();
    }

    private static async Task<int> SeedBookAsync(IDbContextFactory<BookDbContext> factory, Book book, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.Books.Add(book);
        await db.SaveChangesAsync(ct);
        return book.BookId;
    }

    private static async Task<int> SeedBookWithRelationAsync(
        IDbContextFactory<BookDbContext> factory, SearchField field, string? name, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var book = new Book { Title = $"Book for {field} {name}" };
        if (name is not null)
        {
            switch (field)
            {
                case SearchField.Author:
                    var author = await db.ContributorRoles.AsTracking().SingleAsync(r => r.Code == "Author", ct);
                    book.Contributors.Add(new BookContributor
                        { Person = new Person { DisplayName = name, SortName = name }, ContributorRole = author });
                    break;
                case SearchField.Publisher: book.Publisher = new Publisher { Name = name }; break;
                case SearchField.Series:    book.Series = new Series { Name = name }; break;
                case SearchField.Category:  book.Categories.Add(new BookCategory { Category = new Category { Name = name } }); break;
                case SearchField.Format:    book.Format = new Format { Name = name }; break;
                case SearchField.Language:  book.Language = new Language { Name = name }; break;
                case SearchField.Rating:    book.Rating = new Rating { Name = name }; break;
                case SearchField.Status:    book.Status = new Status { Name = name }; break;
                case SearchField.Location:  book.Location = new Location { Name = name }; break;
                case SearchField.Owner:     book.Owner = new Owner { Name = name }; break;
                default: throw new ArgumentOutOfRangeException(nameof(field), field, null);
            }
        }

        db.Books.Add(book);
        await db.SaveChangesAsync(ct);
        return book.BookId;
    }

    private static async Task<int[]> RunAsync(
        IDbContextFactory<BookDbContext> factory, System.Linq.Expressions.Expression<Func<Book, bool>> predicate,
        IReadOnlyCollection<int> seeded, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var ids = await db.Books.Where(predicate).Select(b => b.BookId).ToListAsync(ct);
        return ids.Where(seeded.Contains).Order().ToArray();
    }

    [Fact]
    public async Task EveryTextOperatorMatchesTheExpectedBooks()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var services = BuildServices();
        var factory = services.GetRequiredService<IDbContextFactory<BookDbContext>>();
        var provider = services.GetRequiredService<IBookSearchProvider>();

        var marker = Guid.NewGuid().ToString("N");
        var alpha = await SeedBookAsync(factory, new Book { Title = marker, Subtitle = $"Alpha{marker}Beta" }, ct);
        var beta = await SeedBookAsync(factory, new Book { Title = marker, Subtitle = $"Beta{marker}Alpha" }, ct);
        var missing = await SeedBookAsync(factory, new Book { Title = marker, Subtitle = null }, ct);
        var blank = await SeedBookAsync(factory, new Book { Title = marker, Subtitle = string.Empty }, ct);
        int[] seeded = [alpha, beta, missing, blank];

        var expected = new Dictionary<SearchOperator, (string Value, int[] Ids)>
        {
            [SearchOperator.Contains]    = ($"a{marker}B", [alpha]),
            [SearchOperator.NotContains] = ($"a{marker}B", [beta]),
            [SearchOperator.Equals]      = ($"Alpha{marker}Beta", [alpha]),
            [SearchOperator.NotEquals]   = ($"Alpha{marker}Beta", [beta]),
            [SearchOperator.StartsWith]  = ("Beta", [beta]),
            [SearchOperator.EndsWith]    = ("Beta", [alpha]),
            [SearchOperator.IsEmpty]     = ("ignored", [missing, blank]),
            [SearchOperator.IsNotEmpty]  = ("ignored", [alpha, beta]),
        };
        Assert.Equal(Enum.GetValues<SearchOperator>().Order(), expected.Keys.Order());

        foreach (var (op, (value, ids)) in expected)
        {
            var predicate = provider.BuildTextPredicate(nameof(Book.Subtitle), op, value)!;
            Assert.True(ids.Order().SequenceEqual(await RunAsync(factory, predicate, seeded, ct)), $"Subtitle {op} '{value}'");
        }
    }

    [Fact]
    public async Task TextOperatorsAreCaseSensitive()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var services = BuildServices();
        var factory = services.GetRequiredService<IDbContextFactory<BookDbContext>>();
        var provider = services.GetRequiredService<IBookSearchProvider>();

        var marker = Guid.NewGuid().ToString("N");
        var id = await SeedBookAsync(factory, new Book { Title = $"Dragon{marker}" }, ct);
        int[] seeded = [id];

        Assert.Empty(await RunAsync(factory, provider.BuildTextPredicate(nameof(Book.Title), SearchOperator.Equals, $"dragon{marker}")!, seeded, ct));
        Assert.Empty(await RunAsync(factory, provider.BuildTextPredicate(nameof(Book.Title), SearchOperator.Contains, "DRAGON")!, seeded, ct));
    }

    [Theory]
    [MemberData(nameof(RelationFields))]
    public async Task EveryRelationOperatorMatchesTheExpectedBooks(SearchField field)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var services = BuildServices();
        var factory = services.GetRequiredService<IDbContextFactory<BookDbContext>>();
        var provider = services.GetRequiredService<IBookSearchProvider>();

        var marker = Guid.NewGuid().ToString("N");
        var alpha = await SeedBookWithRelationAsync(factory, field, $"Alpha{marker}Beta", ct);
        var beta = await SeedBookWithRelationAsync(factory, field, $"Beta{marker}Alpha", ct);
        var none = await SeedBookWithRelationAsync(factory, field, null, ct);
        int[] seeded = [alpha, beta, none];

        // Equality folds case, so the expected matches hold with the value in another case.
        var expected = new Dictionary<SearchOperator, (string Value, int[] Ids)>
        {
            [SearchOperator.Contains]    = ($"a{marker}B", [alpha]),
            [SearchOperator.NotContains] = ($"a{marker}B", [beta]),
            [SearchOperator.Equals]      = ($"alpha{marker}beta", [alpha]),
            [SearchOperator.NotEquals]   = ($"ALPHA{marker}BETA", [beta]),
            [SearchOperator.StartsWith]  = ("Beta", [beta]),
            [SearchOperator.EndsWith]    = ("Beta", [alpha]),
            [SearchOperator.IsEmpty]     = ("ignored", [none]),
            [SearchOperator.IsNotEmpty]  = ("ignored", [alpha, beta]),
        };
        Assert.Equal(Enum.GetValues<SearchOperator>().Order(), expected.Keys.Order());

        foreach (var (op, (value, ids)) in expected)
        {
            var predicate = provider.BuildRelationPredicate(field, op, value);
            Assert.NotNull(predicate);
            Assert.True(ids.Order().SequenceEqual(await RunAsync(factory, predicate, seeded, ct)), $"{field} {op} '{value}'");
        }
    }

    [Theory]
    [MemberData(nameof(RelationFields))]
    public async Task RelationMatchingTreatsLikeWildcardsInTheValueLiterally(SearchField field)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var services = BuildServices();
        var factory = services.GetRequiredService<IDbContextFactory<BookDbContext>>();
        var provider = services.GetRequiredService<IBookSearchProvider>();

        var marker = Guid.NewGuid().ToString("N");
        var percent = await SeedBookWithRelationAsync(factory, field, $"{marker} 50% off_now", ct);
        var other = await SeedBookWithRelationAsync(factory, field, $"{marker} 50ish offXnow", ct);
        int[] seeded = [percent, other];

        foreach (var (op, value) in new[]
                 {
                     (SearchOperator.Contains, "50%"),
                     (SearchOperator.StartsWith, $"{marker} 50%"),
                     (SearchOperator.EndsWith, "off_now"),
                 })
        {
            var predicate = provider.BuildRelationPredicate(field, op, value)!;
            var ids = await RunAsync(factory, predicate, seeded, ct);
            Assert.True(ids.SequenceEqual([percent]), $"{field} {op} '{value}'");
        }

        var notContains = provider.BuildRelationPredicate(field, SearchOperator.NotContains, "50%")!;
        var notContainsIds = await RunAsync(factory, notContains, seeded, ct);
        Assert.Equal([other], notContainsIds);
    }

    [Fact]
    public void AFieldWithoutARelationHasNoRelationPredicate()
    {
        using var services = BuildServices();
        var provider = services.GetRequiredService<IBookSearchProvider>();

        Assert.Null(provider.BuildRelationPredicate(SearchField.Title, SearchOperator.Contains, "anything"));
    }
}
