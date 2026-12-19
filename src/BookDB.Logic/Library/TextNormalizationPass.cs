using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data;
using BookDB.Data.DbContexts;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using BookDB.Models.Interfaces;
using BookDB.Models.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BookDB.Logic.Library;

/// <summary>
/// Rewrites every stored string that is not in composed form (NFC), for a library written before every save
/// composed its text. It runs in one transaction, so a failure changes nothing. A unique name that composing
/// would make equal to another row's is merged into that row where the lookup has a merge, and is otherwise left
/// as it is and reported.
/// </summary>
public sealed class TextNormalizationPass
{
    private static readonly MethodInfo SetMethod = typeof(DbContext).GetMethod(nameof(DbContext.Set), Type.EmptyTypes)!;

    // The schema's unique text columns, each with what to do with a row that collides once composed. Category has
    // no constraint in the schema, but the app keeps its names unique as it does every named lookup's.
    private static readonly UniqueText[] UniqueTexts =
    [
        .. LookupMerges.ByLookupType.Select(lookup => new UniqueText(lookup.Key, [nameof(INamedLookup.Name)], lookup.Value)),
        new(typeof(Condition), [nameof(Condition.Name)], Merge: null),
        new(typeof(Edition), [nameof(Edition.Name)], Merge: null),
        new(typeof(Format), [nameof(Format.Name)], Merge: null),
        new(typeof(Rating), [nameof(Rating.Name)], Merge: null),
        new(typeof(ReadingLevel), [nameof(ReadingLevel.Name)], Merge: null),
        new(typeof(Source), [nameof(Source.Name)], Merge: null),
        new(typeof(Status), [nameof(Status.Name)], Merge: null),
        new(typeof(SavedSearch), [nameof(SavedSearch.Name)], Merge: null),
        new(typeof(ContributorRole), [nameof(ContributorRole.Code)], Merge: null),
        // A dismissed cleanup proposal that collides says the same as the row it collides with.
        new(typeof(PersonCleanupIgnore),
            [nameof(PersonCleanupIgnore.ProposedContent), nameof(PersonCleanupIgnore.PersonId), nameof(PersonCleanupIgnore.Kind)],
            (db, sourceId, _, cancellationToken) => db.PersonCleanupIgnores
                .Where(ignore => ignore.PersonCleanupIgnoreId == sourceId)
                .ExecuteDeleteAsync(cancellationToken),
            Reported: false),
    ];

    private readonly IDbContextFactory<BookDbContext> _factory;

    public TextNormalizationPass(IDbContextFactory<BookDbContext> factory)
    {
        _factory = factory;
    }

    public async Task<TextNormalizationResult> RunAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        // The retrying strategy (PostgreSQL) re-runs the whole delegate after a transient failure, which the
        // rolled-back transaction left with nothing done.
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var merged = new List<NormalizationCollision>();
            var leftAsIs = new List<NormalizationCollision>();
            var rowsLeftAsIs = new HashSet<(Type Entity, object Key)>();
            db.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
            foreach (var unique in UniqueTexts)
                await ResolveCollisionsAsync(db, unique, merged, leftAsIs, rowsLeftAsIs, cancellationToken);

            db.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.TrackAll;
            var columns = await ComposeEveryRowAsync(db, rowsLeftAsIs, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new TextNormalizationResult(true, SafetyBackupPath: null, ErrorMessage: null)
            {
                Columns = columns,
                Merged = merged,
                LeftAsIs = leftAsIs,
            };
        });
    }

    // Rows whose unique values are equal once composed: the row already composed survives (else the lowest key),
    // and each row that is not composed is merged into it, or left as it is where the table has no merge. Two
    // composed categories of one name were equal before the pass, and stay the user's to merge.
    private static async Task ResolveCollisionsAsync(
        BookDbContext db,
        UniqueText unique,
        List<NormalizationCollision> merged,
        List<NormalizationCollision> leftAsIs,
        HashSet<(Type Entity, object Key)> rowsLeftAsIs,
        CancellationToken cancellationToken)
    {
        var entityType = db.Model.FindEntityType(unique.Entity)!;
        var key = entityType.FindPrimaryKey()!.Properties.Single();
        var properties = unique.Properties.Select(name => entityType.FindProperty(name)!).ToArray();
        var rows = await Rows(db, unique.Entity).ToListAsync(cancellationToken);

        var groups = rows
            .Select(row => new UniqueRow(
                Key: (int)key.GetGetter().GetClrValue(row)!,
                Values: properties.Select(property => property.GetGetter().GetClrValue(row)).ToArray()))
            .GroupBy(row => string.Join('\u0000', row.Values.Select(value => value is string text
                ? TextNormalization.ToComposedForm(text)
                : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture))), StringComparer.Ordinal)
            .Where(group => group.Count() > 1 && group.Any(row => !row.IsComposed));

        var table = entityType.GetTableName() ?? unique.Entity.Name;
        foreach (var group in groups)
        {
            var survivor = group.Where(row => row.IsComposed).OrderBy(row => row.Key).FirstOrDefault()
                ?? group.OrderBy(row => row.Key).First();
            foreach (var row in group.Where(row => row != survivor && !row.IsComposed).OrderBy(row => row.Key))
            {
                var collision = new NormalizationCollision(table, TextNormalization.ToComposedForm((string)row.Values[0]!));
                if (unique.Merge is null)
                {
                    rowsLeftAsIs.Add((unique.Entity, row.Key));
                    leftAsIs.Add(collision);
                    continue;
                }
                await unique.Merge(db, row.Key, survivor.Key, cancellationToken);
                if (unique.Reported)
                    merged.Add(collision);
            }
        }
    }

    private static async Task<IReadOnlyList<NormalizedColumn>> ComposeEveryRowAsync(
        BookDbContext db, HashSet<(Type Entity, object Key)> rowsLeftAsIs, CancellationToken cancellationToken)
    {
        var counts = new List<NormalizedColumn>();
        foreach (var entityType in db.Model.GetEntityTypes().Where(IsComposedHere))
        {
            var key = entityType.FindPrimaryKey()!.Properties.Single();
            var textProperties = entityType.GetProperties()
                .Where(property => property.ClrType == typeof(string) && !property.IsKey())
                .ToArray();
            var rowsPerProperty = new int[textProperties.Length];
            foreach (var row in await Rows(db, entityType.ClrType).ToListAsync(cancellationToken))
            {
                if (rowsLeftAsIs.Contains((entityType.ClrType, key.GetGetter().GetClrValue(row)!)))
                    continue;
                var entry = db.Entry(row);
                for (var i = 0; i < textProperties.Length; i++)
                {
                    var property = entry.Property(textProperties[i].Name);
                    if (property.CurrentValue is not string text)
                        continue;
                    var composed = TextNormalization.ToComposedForm(text);
                    if (ReferenceEquals(composed, text))
                        continue;
                    property.CurrentValue = composed;
                    rowsPerProperty[i]++;
                }
            }

            var table = entityType.GetTableName() ?? entityType.ClrType.Name;
            for (var i = 0; i < textProperties.Length; i++)
            {
                if (rowsPerProperty[i] > 0)
                    counts.Add(new NormalizedColumn(table, textProperties[i].GetColumnName(), rowsPerProperty[i]));
            }
        }
        return counts;
    }

    // Every table with text of its own. A table holding binary data is left out, so the pass does not read every
    // image into memory: BookImage, whose only text is its MIME type, which is ASCII.
    internal static bool IsComposedHere(IEntityType entityType) =>
        entityType.BaseType is null
        && !entityType.IsOwned()
        && !entityType.HasSharedClrType
        && entityType.FindPrimaryKey() is { Properties.Count: 1 }
        && entityType.GetProperties().Any(property => property.ClrType == typeof(string) && !property.IsKey())
        && !entityType.GetProperties().Any(property => property.ClrType == typeof(byte[]));

    // IQueryable<T> is covariant, so a typed set is enumerable as objects without a cast in the query.
    private static IQueryable<object> Rows(BookDbContext db, Type entity) =>
        (IQueryable<object>)SetMethod.MakeGenericMethod(entity).Invoke(db, null)!;

    private sealed record UniqueText(
        Type Entity, string[] Properties, LookupMerges.MergeAsync? Merge, bool Reported = true);

    private sealed record UniqueRow(int Key, object?[] Values)
    {
        public bool IsComposed => Values.All(value =>
            value is not string text || ReferenceEquals(TextNormalization.ToComposedForm(text), text));
    }
}
